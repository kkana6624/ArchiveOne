# ADR 003: 読み取りオフセット補正とAccurateRip照合

- 日付: 2026-12-18
- 状態: 採用（2026-12-18 承認。末尾の「決定事項」を参照）
- 関連: [ADR 001](001-cd-ripping-library-selection.md)、[ADR 002](002-winui3-ui-redesign.md)、[STATUS.md](../STATUS.md)

## 背景

要件では、AccurateRipによる照合と、ドライブオフセットの自動補正が Must になっている（DETAILEDREQUIREMENTSSPECIFICATION.md 21〜24行目、REQUIREMENTS.md 58行目・63行目）。現在のコード（a0b733f）には、次のものがない。

- オフセット補正
- AccurateRip の計算・照合
- ドライブ識別（SCSI INQUIRY）
- 取り込みログ

現状の読み取りと保存は次のとおり。

- **読み取り:** `IOCTL_CDROM_RAW_READ`（TrackMode=CDDA）で、トラックごとに `[StartFrame, EndFrame)` を読む。次トラックのプリギャップ（index 00）は前トラックに含まれる。`MultiReadRippingStrategy` が一致読み・リトライ・キャッシュ対策を行う。
- **保存:** トラックごとに一時ファイルへ書き、タグを書いてから確定名へ移動する（上書き禁止）。確定はトラック単位で、アルバム全体のトランザクションではない（ADR 002）。
- **結果の型:** `RipDiscUseCase` は `Result` だけを返し、警告を返す経路がない。

本ADRの値はすべて、下の「出典」の一次資料、またはそれに近い実装で確認した。確認できなかった値は「未確認」と明記し、推測で埋めていない。

## 1. AccurateRip の仕様

### 1.1 サンプルとCRC

1サンプルは、ステレオ1フレーム分（4バイト）の CDDA を、リトルエンディアンの `uint32` として読んだ値である（下位16ビットが左、上位16ビットが右）[S1][S2][S3]。

v1 は次のように計算する。

```
N    = トラックのサンプル数
from = (最初の音声トラック) ? 5*588 : 0        // 2940
to   = (最後の音声トラック) ? N - 5*588 : N
crc  = 0; m = 1                                // m は 1 始まりの位置
for i in 0..N-1:
    if (m >= from && m <= to) crc += m * s[i]  // mod 2^32
    m++
```

- 乗数 `m` はトラック先頭を1として、除外範囲でも加算を続ける。除外範囲で起点を取り直すことはない [S1][S2][S3][S4]。
- v2 は64ビット積の上位と下位を足す。範囲と乗数は v1 と同じ [S1#2][S2][S3][S4]。

```
p = (uint64)s[i] * (uint64)m
crc2 += (uint32)(p >> 32) + (uint32)p          // mod 2^32
```

v1 は v2 の下位部分の和と一致するため、1回の走査で両方を計算できる（arver `_audio.c` 107〜120行目）。

### 1.2 除外するサンプル範囲

除外範囲は前後で1サンプルずれる。

| 対象 | 除外範囲 | 根拠 |
|---|---|---|
| 最初の音声トラックの先頭 | 先頭 **2939** サンプル（`m` = 1〜2939）。`m` = 2940 から加算する | S1（`>= CheckFrom`）、S4（`offs0 = 5*588-1`） |
| 最後の音声トラックの末尾 | 末尾 **2940** サンプル（`m > N-2940`） | S1（`<= CheckTo`）、S4 |

- 1曲だけのディスクでは、両方の除外を適用する。
- 「最初」「最後」は音声トラックの中で数える。データトラックは含めない。
- 除外範囲は、オフセット補正で読めずにゼロで埋まる部分を吸収するためのものと解釈できる（±5セクタ以内）。この解釈は CUETools の実装からの推論であり、Spoon（AccurateRip の作者）が明言したものではない。

### 1.3 CRC450（オフセット検出用）

- トラックのセクタ番号 450 の1セクタ（588サンプル）について、乗数を1から取り直して計算した v1 形式の値である [S1][S4 168〜176・620〜622行目]。
- 別プレスとのオフセット差を見つけるために使う。通常の照合には使わない。

### 1.4 ディスクID

入力は TOC の LBA で、150 は加えない。通常、トラック1の LBA は 0 である [S1][S4][S3]。

```
audio   = 音声トラックの開始LBA（TOC順、データトラックは除く）
leadout = ディスク全体のリードアウトLBA
id1 = Σ audio[j] + leadout                                   (mod 2^32)
id2 = Σ max(audio[j],1) * (j+1) + max(leadout,1) * (len(audio)+1)   (mod 2^32)
      // j は音声トラックだけで数えた 0 始まりの番号（TOCのトラック番号ではない）
cddb = FreeDB ID（全トラックとデータトラックを含む。既存の DiscIdCalculator.CalculateFreeDbId と同じ計算）
```

- **CD-Extra:** `leadout` には、データセッションの終わりを含む本当のリードアウトを使う。実装では `Disc.AudioLeadOutFrame`（MusicBrainz 用の音声の終わり）ではなく、最終トラック（データトラックを含む）の `EndFrame` を使う。`CalculateFreeDbId` と同じ値である。「データトラック開始 − 11400」は使わない。arver の文書に、EAC と dBpoweramp で検証された例がある [S3 data_track.md 195〜216行目]。
- **ミックスモード（先頭がデータトラック）:** `j` は音声トラックの番号である。whipper は TOC のトラック番号を使っており、誤りが報告されている [S3 data_track.md 244〜258行目]。
  - このときレスポンスには、データトラック1用のダミー枠が入る。また、最後の音声トラックの項目がない [S3 302〜306・354〜366行目]。
  - 実装と照合の方法は、テストデータで確かめるまで**未確定**とする。

### 1.5 問い合わせ

```
https://www.accuraterip.com/accuraterip/{id1&0xF:x}/{(id1>>4)&0xF:x}/{(id1>>8)&0xF:x}/dBAR-{音声トラック数:000}-{id1:x8}-{id2:x8}-{cddb:x8}.bin
```

- 16進は小文字で、ゼロ埋めする [S1][S4 829〜830行目][S3 database.py 200〜204行目]。
- CUETools は https を、whipper と arver は http を使っている。どちらかが必須かは**未確認**である。
- HTTP 404 はデータベース未登録を意味する。それ以外のエラーはアクセス失敗として扱う [S4 1330〜1335行目][S3 database.py 296行目]。
- 問い合わせ間隔の公式値は**未確認**。CUETools は 0.5 秒以上空けている [S4 809・838〜844行目]。
- User-Agent の規定は**未確認**。whipper と arver は「アプリ名/版 URL」を送っている。

### 1.6 レスポンスの形式

ファイルは 0 個以上のチャンク（プレス・提出群）の連結で、ファイルの終わりまで読む。整数はリトルエンディアンで、パディングはない [S1][S4 858〜904行目][S3 database.py 16〜65行目]。

```
チャンク = ヘッダ(13バイト) + trackCount × トラック項目(9バイト)
  ヘッダ:     u8 trackCount, u32 discId1, u32 discId2, u32 cddbId
  トラック項目: u8 confidence, u32 trackCrc, u32 crc450
```

- **v1 と v2 の見分け方:** ファイルには版の区別がない。v2 の値は「別のプレスのように並んで」入っている [S1#2]。そのため、自分の v1 と v2 の両方をすべてのチャンクと比べる。
- **confidence:** 一致した提出の数（times ripped）。上限があり、200 は「200以上」を意味する [S1]。
- **値が 0 の項目:** CRC 0 は「データなし」を意味する [S1]。

### 1.7 利用条件（重要）

- アルゴリズムのコードについて、Spoon は著作権を主張しておらず、自由に使ってよいと述べている [S6 返信#3]。自作の実装には制約がない。
- 一方、データベースの利用には事前の合意が必要である [S7]。
  - 第三者のアプリから使う場合は、オープンソースの取得コードを流用する場合も含めて、事前の合意（prior agreement）が要る。
  - データベースの著作権は Illustrate にあり、アクセスは承認されたプログラムに限られる。
  - 商用利用には商用ライセンスが要る。
  - arver の README には「Used with permission.」とある。
- `DriveOffsets.bin` が同じ制限の対象かは**未確認**である。
- 調査の途中、この条件を把握する前に、調査担当が `DriveOffsets.bin` を一般的な User-Agent で匿名のまま1回だけ取得した（形式の確認のため）。dBAR ファイルは取得していない。

## 2. ドライブオフセット

### 2.1 符号の規約

AccurateRip と EAC の「+N」は、ドライブが N サンプル早いデータを返すことを表す。補正後の出力サンプル `p` には、ドライブ上のサンプル `p + N` を使う。正の値なら、ディスク上でより後ろを読むことになる [S4 SCSIDrive.cs 1283〜1320行目][S5 cd-paranoia.c 1308行目][S8]。

- データベースの値は、加工せずにそのまま使う。基準の「+30 ずれ」論争には関わらず、30 を足し引きしない [S9]。
- 取り込みに必要なのは読み取りオフセットだけで、書き込みオフセットは扱わない。

### 2.2 決め方の比較

| 方式 | 利点 | 欠点 |
|---|---|---|
| A. AccurateRip の DriveOffsets データベース | 利用者の手間がない。ほとんどのドライブが登録済み | 下記のとおり |
| B. 利用者による手入力 | オフラインで動き、単純で、ユニットテストしやすい | 符号や値の誤りを検出できない |
| C. キーディスクによる自動検出 | 正確で、利用者の誤りを防げる | 下記のとおり |

**A の詳細**
- 形式は 69 バイトのレコードの連続。中身は `int16 LE オフセット`、`33バイト ASCII 名`（NUL 詰め）、`34バイト 不明` [S4 AccurateRip.cs 1258〜1272行目]。2026-12-18 に取得したファイルは 339618 バイトで、4922 件あった（調査時の実測）。
- 名前は SCSI INQUIRY の `Vendor.TrimEnd().PadRight(8) + " - " + Product.TrimEnd()` で、完全一致で照合する [S4 SCSIDrive.cs 1264〜1271行目]。
- 欠点:
  - INQUIRY 情報が必要になる。現在は取得していない。
  - 名前には INQUIRY の固定長フィールドに由来する空白が含まれる（例 `PLEXTOR  - DVDR   PX-716A`）。キーの組み立てが1文字でも違うと一致しない。実際の表記揺れがあるかは**未確認**。
  - 利用条件が未確認（1.7）。
  - ネットワークとキャッシュが要る。
  - 不明 34 バイトの意味は**未確認**。
- 優先順位は CUERipper に倣い、利用者の設定、データベース、0 の順にする [S4 frmCUERipper.cs 342〜348行目]。

**C の詳細**
- 欠点:
  - AccurateRip データベースへのアクセスが必要で、利用条件の問題がある。
  - 登録済みのディスクが必要になる。
- whipper は候補ごとに読み直す方式で、遅い [S10 command/offset.py]。
- CUETools は、読み取ったデータ（設定したオフセットを適用した後。未設定なら 0）について、±2939 サンプルの各オフセットで CRC をソフトウェア上で計算し直して照合する [S4 AccurateRip.cs 1358行目、GenerateFullLog 1025〜1190行目]。
- EAC は、2枚のディスクで同じ値が出ることを推奨している [S8]。

### 2.3 推奨

- **第1段階は B（手入力）にする。**
  - ドライブごとに `ReadOffsetSamples`（int、AR/EAC の符号）を保存する。
  - 未設定（null）と 0 は区別する。
  - 設定画面には driveoffsets.htm への案内を表示する。
- **A は、利用条件が確認でき、INQUIRY 取得を実装した後に、手入力の初期値として追加する。**
  - INQUIRY は `IOCTL_STORAGE_QUERY_PROPERTY` の `StorageDeviceProperty` で取れる見込みだが、データベースのキーと同じ文字列になるかは**未確認**。
- **C は第2段階とする。** CUETools 方式（1回読んでずらしながら照合）を採り、2枚の一致を条件にする。

## 3. オフセット補正の実装方式

### 3.1 読むセクタ範囲

ディスクを1本の連続したサンプル列とみなし、トラックの出力サンプル `s` に、ディスクのサンプル `s + offset` を使う。CUERipper と cd-paranoia はこの考え方で実装している [S4 SCSIDrive.cs 1283〜1300行目][S5 1177〜1184・1305〜1324行目]。

```
startSample = track.StartLba * 588 + offset
endSample   = track.EndLba   * 588 + offset          // 半開区間
firstSector = floorDiv(startSample, 588)
lastSector  = ceilDiv(endSample, 588) - 1
skipBytes   = floorMod(startSample, 588) * 4          // 先頭セクタで捨てるバイト数
```

| オフセット | 読む範囲 | 余分に読む部分 |
|---|---|---|
| 正（例 +6、+667） | TOC 範囲を `floor(offset/588)` セクタ後ろへずらす。端数があれば最後に1セクタ多く読む | 末尾は次トラック（または音声領域外）の先頭を使う |
| 負（例 −54） | 前へずらし、端数を 0〜587 に正規化する（−54 は −1 セクタ + 534 サンプル）。端数があれば1セクタ多く読む | 先頭は前トラック（または音声領域外）の末尾を使う |

`skipBytes` の後から、ちょうど `(EndLba − StartLba) × 2352` バイトだけを取る。

- 端数 `r = floorMod(offset, 588)` が 0 でなければ、TOC の長さより1セクタ多く読む。最終セクタの末尾 `(588 − r) × 4` バイトは捨てる。
- 確かめた例（トラックの開始 S、終了 E）:
  - +6 → S〜E を読み、末尾 2328 バイトを捨てる。
  - +667 → S+1〜E+1、2036 バイト。
  - −54 → S−1〜E−1、216 バイト。
  - −589 → S−2〜E−2、4 バイト。
  - 端数 r は cd-paranoia の例と一致する [S5 1133〜1153行目]。
- 出力の長さは TOC の長さのままなので、既存のサイズ検証と WAV ヘッダの前提は変わらない。

### 3.2 トラック境界をまたぐデータ

- 隣のトラックのセクタも、通常どおり一致読み（MultiRead）で読む。
- 現在の境界（index 01 から次の index 01 まで、プリギャップは前トラックに含む）は、AccurateRip の前提と同じなので変えない。CUETools は、トラックの範囲を `toc[i].Start*588` から `toc[i+1].Start*588` までとし、最初の音声トラックのプリギャップは照合の対象外にしている [S4 AccurateRip.cs 415〜417・576〜583行目、CDImage.cs 167〜175行目]。
- トラックの先頭から順番に読む場合、境界のセクタは2回読むことになる。最初はキャッシュせず2回読む方式にする（単純さを優先）。読み取り回数が問題になったら、境界セクタだけを持ち越す最適化を検討する。

### 3.3 リードイン・リードアウト

- 読める範囲の下限と上限は次のとおり。
  - 下限は、先頭トラックが音声なら LBA 0 とする。トラック1より前の隠しトラック（HTOA）も含む。先頭がデータトラック（ミックスモード）なら、最初の音声トラックの開始LBAとする [S5 cd-paranoia.c 1309〜1312行目][S4 SCSIDrive.cs 1034〜1036行目]。
    - 下限をトラック1の index 01 にすると、HTOA のあるディスクで、負のオフセットのときに読めるはずの音声をゼロで埋めてしまう。
  - 上限は `Disc.AudioLeadOutFrame`、CD-Extra なら第1セッションの終わり。
    - cd-paranoia の上限はディスク最終トラックの終わりである [S5 1314〜1316行目]。CD-Extra でデータトラックを CDDA として読まないよう、意図的にそれより狭くしている。
- 範囲外のサンプルはゼロで埋め、範囲外は読まない（オーバーリードしない）。ゼロで埋める方式は、cd-paranoia と CUERipper の既定の動作に倣う [S5 1506〜1531・1647〜1675行目][S4 SCSIDrive.cs 1123〜1129・1193〜1229行目]。
- ゼロで埋まるのは最大 |offset| サンプルで、1.2 の除外範囲（2939 / 2940）に収まる。|offset| < 2939 であれば照合に影響しない。それを超えるオフセットは設定の時点で拒否する。2026-12-18 時点の DriveOffsets.bin では、どの値も −1164〜+1776 に収まっていた（調査時の実測）。
- 理由:
  - `IOCTL_CDROM_RAW_READ` で範囲外を読めるかは保証がない。cd-paranoia の作者は、多くのドライブで読み取りエラーになり、一部ではハングすると警告している [S5 1159〜1166行目]。
  - ミックスモードでデータトラックを CDDA として読むことも避けたい。
- ゼロで埋めたサンプル数は、トラックの結果に記録する。
- オーバーリードは、SPTI の READ CD を導入するときに再検討する（ADR 001 の見直しと同時）。

### 3.4 キャッシュ対策（`CacheDefeatDistanceSectors`）との関係

- オフセットは、読み取り戦略に渡す前の物理 LBA の段階で反映させる。`SecureRipperService` がずらした物理範囲を求め、`MultiReadRippingStrategy` は物理セクタだけを扱う。
- この構成なら、比較読みとキャッシュ対策は同じ物理セクタを対象にし、オフセットを意識しない。cd-paranoia のキャッシュモデルも、ずらした後の物理 LBA を基準にしている [S5 cd-paranoia.c 1308行目、paranoia.c 2528〜2580・2704行目]。
- ダミー読みの位置（`sector ± 10000`）は、範囲外になると失敗するが無視される（現状どおり）。範囲を [0, リードアウト) に収める修正は、必要と分かった時点で別に行う。
- 補正によって1回の読み取りは最大1セクタ増え、境界では隣のトラックを読む。それでも距離 10000 セクタは、チャンクの長さとずれの合計を十分に上回るので変えない。
- キャッシュ対策とオフセットの関係を直接扱った一次資料は見つからなかった。
- DETAILEDREQUIREMENTSSPECIFICATION.md 28行目では「Defeat Audio Cache」が Won't になっており、実装と矛盾している。本ADRでは扱わない。

## 4. 照合結果の扱い

### 4.1 判定と確定

照合の流れは次のとおり。

1. 取り込みの開始時に、データベースの応答を1回取得する。
2. CRC はトラックの PCM を流しながら計算する。パイプラインのプロデューサに、エンコーダと並ぶもう1つの受け手として追加する。
3. 各トラックの完了時、確定名へ移動する前に判定する。

既存のトラック単位の確定（ADR 002）は変えない。

| 結果 | 確定 | 記録 |
|---|---|---|
| 一致（v1 または v2 が、いずれかのチャンクと一致） | 確定 | 版、confidence、一致したチャンク |
| 不一致（ディスクは登録済み、トラックは一致なし） | **警告付きで確定** | 自分の v1/v2、データベースの最大 confidence |
| データベース未登録（404） | 確定（未照合） | 「未登録」 |
| 取得失敗・タイムアウト・照合無効 | 確定（未照合） | 理由 |
| オフセット未設定 | 確定（未照合）。CRC は計算して記録する | 「オフセット未設定」 |
| ミックスモードなど未対応の構成 | 確定（未照合） | 理由 |

不一致でも失敗にしない理由:
- MultiRead の一致読みは通過している。不一致の原因には、未登録のプレスやオフセット設定の誤りも含まれる。
- 失敗にすると、一時ファイルが削除されて取り直しもできなくなる。
- EAC と dBpoweramp も、ファイルは残して結果を報告する。

照合の成否は、ネットワークの状態によって取り込みを失敗させない。不一致のときにファイルを確定しない「厳格モード」は作らない（決定事項 4）。

### 4.2 結果の置き場所

- **UseCase の戻り値:** 警告を返す経路がないため、トラックごとの照合結果を含む DTO（例 `RipDiscReport`）を `Result<RipDiscReport>` で返す。`IRipDiscUseCase` の戻り値を変更する。
- **UI:** トラックの行に、一致・不一致・未照合を表示する。
- **ログ:** `ILogger` に出力する（現在は Debug プロバイダのみ）。
- **タグ:** 第1段階では書かない。
  - Picard には標準のキーがない。
  - dBpoweramp 系のキー名（ACCURATERIPRESULT など）は一次資料で確認できていない（**未確認**）。
- **検証ログファイル:** EAC 形式のログ（要件 26・58行目、Should）として、将来作る。
  - 4.2 の DTO を、そのまま出力の元データにできる形にしておく。

## 5. 自作か、既存ライブラリか

| 候補 | ライセンス | 状況 |
|---|---|---|
| CUETools.AccurateRip | GPL-2.0-or-later（ルートの License.txt。ファイル単位の表記はない）。依存先の CUETools.Codecs は LGPL-2.1-or-later だが、全体として GPL になる結論は変わらない | 保守は続いている（v2.2.6、2024-06。最終 push 2026-09）。NuGet にはない。netstandard2.0 だが、CDImage・Codecs・Parity に依存し、`HttpWebRequest`（SYSLIB0014）を使う。API は `IAudioDest` / `CDImageLayout` に依存する |
| accuraterip-checksum（C） | GPLv3 | CLI。最終更新 2018 |
| whipper / arver（Python） | GPL-3.0 | .NET に組み込めない |
| libcdio-paranoia | GPL-3.0 | ネイティブ。Windows ではビルドと P/Invoke が必要 |
| .NET の NuGet パッケージ | なし | 検索で0件 |
| 自作 | 本リポジトリに従う | 計算・ID・URL・解析で C# 200〜400 行程度、補正で約 100 行 |

**推奨: 自作する。**
- 理由:
  - 処理は小さく、合成した PCM で全部ユニットテストできる。
  - Spoon は自分のコード片について著作権を主張していない [S6]。
  - GPL のライブラリを組み込むと、アプリ全体を GPL で配布する必要がある。
- 実装時の注意:
  - GPL のコードを書き写さない。参照と出典の記載にとどめる（クリーンルーム）。
  - 出典はコードコメントに残す。
- 前提として確認が必要な点:
  - 提案の時点では、本リポジトリにライセンスファイルがなかった（`gh repo view` の licenseInfo も null）。
  - 承認時に MIT と決めた（決定事項 2）。GPL のライブラリは組み込まない。

## 6. ADR 001 との関係

- **AccurateRip を自作する方針は維持する。**
  - ADR 001 が CUETools を退けた理由のうち、「2015年以降開発停止」は現在は当てはまらない。「.NET 10 対応が不明」も、netstandard2.0 版があるので弱くなった。
  - 現在の決定的な理由は、ライセンス（GPL）と NuGet にないことである。
  - ADR 001 の見直しトリガー「CUETools が NuGet に戻った場合」は、ライセンスの理由が残るため、単独では見直しの理由にならない。
- **C2 は本ADRの対象外とする。**
  - `IOCTL_CDROM_RAW_READ` は、文書上 `TRACK_MODE_TYPE` の `RawWithC2` / `RawWithC2AndSubCode` で C2 付きの読み取りを定義している（https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntddcdrm/ne-ntddcdrm-_track_mode_type）。実際のドライブとクラスドライバで有効な C2 が返るかは**未確認**。
  - オーバーリードと FUA 読みには SPTI（READ CD / READ(12)）が必要になる。
  - SPTI の導入は別の ADR で決める。ADR 001 の「C2 を自作する」という前提は、その ADR で見直す。
- 本ADRが承認されたら、ADR 001 には本ADRへの参照を追記するだけにし、判断内容は記録としてそのまま残す。

## 7. 実装の段取り（承認後）

1. **Domain:** `AccurateRipChecksum`（v1/v2 を同時に計算、除外範囲、ストリームでの逐次計算）、`AccurateRipDiscId`（id1・id2・cddb・URL）、応答の解析。
   - テストベクトルは公開資料の実例（arver の文書例など）と、合成データで手計算した値に限る。
2. **読み取り:** `ReadOffsetSamples` に基づく物理範囲の計算、隣接トラックの読み取り、ゼロ埋め、範囲の検証。
   - `ICdDrive` は変えず、`SecureRipperService` の内側で実装する。
3. **設定:** ドライブごとのオフセットの手入力と保存、未設定の扱い、±2939 の範囲検証。
4. **照合:** Application に `IAccurateRipClient`、Infrastructure に HTTP 実装（MusicBrainzClient に倣う）。`RipDiscUseCase` への組み込み、`RipDiscReport`、UI 表示。
   - HTTP 実装は偽ハンドラでテストする。
   - 実際のサーバーへの接続は、Illustrate の許可が出るまで既定で無効にする（決定事項 1）。
5. **（条件付き）** INQUIRY の取得と DriveOffsets の参照。**（第2段階）** キーディスクによる検出。

## 決定事項（2026-12-18 承認）

本ADRの推奨案を採用する。提案時の判断事項は、次のとおり決定した。

1. **データベースの利用許可:** AccurateRip の利用許可を Illustrate に申請する。
   - 許可が出るまで、実サーバーへの接続は既定でオフにする。
   - テストは偽のサーバーだけで行う。
   - `DriveOffsets.bin` など、データベース由来のファイルはリポジトリに含めない。
2. **ライセンス:** 本リポジトリのライセンスは MIT とし、ルートに `LICENSE` を置く。
   - LAME と FLAC のライセンス文書は `encoders/` に同梱する。
   - GPL の実装（CUETools、arver など）は仕様の確認にだけ使い、コードは移植しない。
3. **オフセットの取得:** 第1段階は手入力だけにする。設定画面に、AccurateRip のドライブ一覧ページ（driveoffsets.htm）を調べるよう案内を表示する。
4. **不一致の扱い:** 不一致のときは警告付きで確定する。報告には一致した登録件数（confidence）を含める。厳格モードは作らない。
5. **ミックスモード:** 先頭がデータトラックのディスクは、当面「未照合」として扱う。
6. **戻り値:** `IRipDiscUseCase` の戻り値を `Result<RipDiscReport>` に変更する。

## 出典

コードの行番号は、次のコミットに固定して確認した。

- [S1] Spoon（AccurateRip の作者）「AccurateRip CRC Calculation」dBpoweramp フォーラム、投稿 #1（2010-02-16、v1・ディスクID・URL・構造体・CRC450）、#2（2010-03-29、v2）。http://forum.dbpoweramp.com/showthread.php?20641-AccurateRip-CRC-Calculation
- [S2] leo-bogert/accuraterip-checksum @ d140d8b0、`accuraterip-checksum.c` 61〜129行目。GPLv3。
- [S3] arcctgx/arver @ f66afcf4：`arver/disc/fingerprint.py`、`arver/disc/database.py`、`arver/audio/_audio.c`、`doc/data_track.md`。GPL-3.0。
- [S4] gchudov/cuetools.net @ f2ec33486c233827c39d782111bbcb657f24a7e9：`CUETools.AccurateRip/AccurateRip.cs`、`CUETools.CDImage/CDImage.cs`、`CUETools.Ripper.SCSI/SCSIDrive.cs`、`CUERipper/frmCUERipper.cs`。GPL-2.0-or-later。
- [S5] rocky/libcdio-paranoia @ 21f70e40：`src/cd-paranoia.c`、`lib/paranoia/paranoia.c`、`lib/paranoia/p_block.h`。GPL-3.0。
- [S6] HydrogenAudio「Generating Accuraterip checksums」topic 97603（返信#3 2012-10-27、#22 2013-04-04）。https://hydrogenaudio.org/index.php?topic=97603.0
- [S7] AccurateRip「3rd Party Access」https://www.accuraterip.com/3rdparty-access.htm
- [S8] EAC「Offset Technology」https://www.exactaudiocopy.de/offset-technology/ 、「Offset Questions」https://exactaudiocopy.de/offset-questions/
- [S9] dBpoweramp フォーラム「AccurateRip 2.0 and the 30 frame non-issue」（2009-10-05）https://forum.dbpoweramp.com/forum/dbpoweramp/cd-ripper/19199-accuraterip-2-0-and-the-30-frame-non-issue
- [S10] whipper-team/whipper @ 71251a0b：`whipper/common/accurip.py`、`whipper/image/table.py`、`whipper/command/offset.py`、`whipper/program/cdparanoia.py`。GPL-3.0。
- AccurateRip ドライブオフセット一覧：https://www.accuraterip.com/driveoffsets.htm

## 未確認の事項

- `DriveOffsets.bin` が第三者利用の制限の対象か。34 バイトの不明領域の意味。
- 問い合わせ間隔と User-Agent の公式な規定。http と https のどちらかが必須か。
- `IOCTL_STORAGE_QUERY_PROPERTY` で取れる Vendor / Product の文字列が、データベースのキーと一致するか。
- ミックスモードの応答の枠の並び（arver の記述だけで、独自の検証はしていない）。
- 除外範囲がゼロ埋めを吸収するための設計だという点（実装からの推論）。
- dBpoweramp のタグのキー名。
- `IOCTL_CDROM_RAW_READ` の `RawWithC2` で、実際に有効な C2 情報が返るか。
