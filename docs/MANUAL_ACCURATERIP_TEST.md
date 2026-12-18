# 手動テスト: EAC の WAV で AccurateRip CRC を確かめる

`ArchiveOne.Tests/Manual/EacAccurateRipChecksumTests.cs` は、EAC（Exact Audio Copy）でリッピングした WAV ファイルから、Domain の `AccurateRipChecksum` で AccurateRip v1・v2 の値を計算します。その値が EAC ログの値と一致するかを確かめます。

**音源ファイル（WAV・FLAC など）と実際の EAC ログは、リポジトリにコミットしないでください。** 下の JSON ファイルも、リポジトリの外に置いてください。

## 1. ファイルを用意する

- EAC で、トラックごとに 1 ファイルの WAV としてリッピングします（「Copy Selected Tracks」→「Uncompressed」）。
  - ギャップの扱いは、EAC の既定の「Append Gaps To Previous Track」にしてください。AccurateRip はトラックを「その INDEX 01 から次のトラックの INDEX 01 まで」として計算します（ADR 003 の 1.2 節）。ほかのモードの WAV では、トラックの境界がずれます。
  - ディスク全体を 1 つのファイルにしたイメージ（`Copy Image`）には対応していません。
  - FLAC からデコードした WAV でも構いません（ロスレスなので PCM は同じです）。
- WAV は PCM・16 ビット・ステレオ・44100 Hz であることが必要です。ほかの形式は、テストでエラーになります。
- **オフセットについて:** EAC は、ドライブの読み取りオフセットを補正してから WAV を書き、AccurateRip の値を計算します。そのため、WAV から計算した値は、オフセットを考えずにそのままログの値と一致するはずです。ログの `Read offset correction` が、そのドライブの正しい値になっていることを確認してください。

## 2. EAC ログから値を写す

EAC ログの各トラックには、次のような行があります（値は説明用の例です）。

```
     Test CRC F832191F
     Copy CRC F832191F
     Accurately ripped (confidence 16)  [FB4541D5]  (AR v2)
     Copy OK
```

- `Test CRC` と `Copy CRC` は EAC 独自の CRC で、**AccurateRip の値ではありません**。写さないでください。
- 写すのは、`Accurately ripped` の行の **最初の `[...]` の 8 桁** です。末尾の `(AR v2)` なら `v2` に、`(AR v1)` なら `v1` に書きます。
  - 下の出典のログでは、EAC はトラックごとに v1 か v2 のどちらか一方だけを出力しています。したがって、ふつうは片方だけを書きます。
- 一致しなかったトラックは、次のような行になります。

  ```
  Cannot be verified as accurate (confidence 4)  [52C7D72C], AccurateRip returned [CB910DDD]  (AR v2)
  ```

  最初の `[52C7D72C]` が EAC がファイルから計算した値で、`AccurateRip returned` の後ろはデータベースの値です。このテストで比べるのは **最初の値** です（このテストは、データベースとの一致ではなく、計算方法が EAC と同じかどうかを確かめます）。
- ログ末尾の `AccurateRip summary` の `Track  1  accurately ripped (confidence 16)  [FB4541D5]  (AR v2)` も、同じ値です。
- できれば `Accurately ripped` のトラックを使ってください。その値は、EAC とデータベースの両方が同じ値を出したことを意味します。

ログ形式の出典（実際の EAC ログを掲載したもの）:

- EAC V1.6 の `AccurateRip summary`（`accurately ripped ... [XXXXXXXX]  (AR v2)`）: HydrogenAudio topic 123749 https://hydrogenaudio.org/index.php/topic,123749.0.html
- EAC V1.3 の `Cannot be verified as accurate ... [X], AccurateRip returned [Y]  (AR v2)`: HydrogenAudio topic 113620 https://hydrogenaudio.org/index.php/topic,113620.0.html
- EAC V1.0 beta 3 の `(AR v1)` と `(AR v2)` の混在、および `Test CRC`・`Copy CRC` が別の値であること: dBpoweramp フォーラム 26329 https://forum.dbpoweramp.com/forum/dbpoweramp/cd-ripper/26329-ar-rip-confidence-1-question 、22854 https://forum.dbpoweramp.com/forum/dbpoweramp/cd-ripper/22854-about-accuraterip-v1-and-v2

**未確認の点:** EAC の公式文書で、括弧の値の意味を説明したものは見つかりませんでした。「最初の `[...]` がファイルから計算した値」「`(AR vN)` がその値の版」という説明は、上のログの形（一致しない行で、データベースの値が `AccurateRip returned` の後ろに別に出ること）からの判断です。

## 3. JSON ファイルを書く

JSON の配列で、1 トラックを 1 要素として書きます。コメント（`//`）と末尾のカンマは使えます。

```json
[
  { "wav": "D:\\rips\\Album\\01 Track.wav", "isFirstAudioTrack": true,  "isLastAudioTrack": false, "v2": "FB4541D5" },
  { "wav": "05 Track.wav",                  "isFirstAudioTrack": false, "isLastAudioTrack": false, "v1": "[A1D2FEB4]" },
  { "wav": "09 Track.wav",                  "isFirstAudioTrack": false, "isLastAudioTrack": true,  "v2": "680AF11D" }
]
```

| キー | 必須 | 内容 |
| --- | --- | --- |
| `wav` | はい | WAV のパス。相対パスは、JSON ファイルのあるフォルダが基準です。 |
| `isFirstAudioTrack` | はい | ディスクの最初の音声トラックなら `true`。先頭の 2939 サンプルを計算から除きます。 |
| `isLastAudioTrack` | はい | ディスクの最後の音声トラックなら `true`。末尾の 2940 サンプルを計算から除きます。 |
| `v1` | どちらか一方は必須 | `(AR v1)` の値。8 桁の 16 進数。`[` `]` は付いていても構いません。 |
| `v2` | 〃 | `(AR v2)` の値。書式は `v1` と同じです。 |

- 1 トラックだけのディスクなら、`isFirstAudioTrack` と `isLastAudioTrack` の両方を `true` にします。
- 最初・最後の判定は、ディスクの **音声トラック** を基準にします。CD-Extra（最後がデータトラック）では、最後の音声トラックを `isLastAudioTrack: true` にします。
- 除外するサンプル数は ADR 003 の 1.2 節と `AccurateRipChecksum` のコメントを参照してください（出典は Spoon の「AccurateRip CRC Calculation」）。

## 4. 実行する

PowerShell:

```powershell
$env:ARCHIVEONE_RUN_MANUAL_TESTS = "1"
$env:ARCHIVEONE_EAC_AR_CASES = "D:\rips\Album\eac-ar-cases.json"
dotnet test ArchiveOne.Tests/ArchiveOne.Tests.csproj --filter "FullyQualifiedName~ArchiveOne.Tests.Manual&FullyQualifiedName~AccurateRip" --logger "console;verbosity=detailed"
```

- 各トラックについて、計算した v1・v2 と、期待値との一致・不一致が出力されます（`--logger "console;verbosity=detailed"` を付けたとき）。
- 1 つでも不一致があれば、テストは失敗し、不一致のトラックを一覧で示します。
- `ARCHIVEONE_RUN_MANUAL_TESTS` が `1` でなければ、ほかの手動テストと同じく **スキップ** と表示されます。
- `ARCHIVEONE_RUN_MANUAL_TESTS=1` なのに `ARCHIVEONE_EAC_AR_CASES` がない、ファイルがない、JSON の書き方が正しくないときは、テストは **失敗** し、何を設定すればよいかをメッセージで示します（黙って成功することはありません）。

## 不一致のときに確かめること

- ギャップのモードが「Append Gaps To Previous Track」か。
- `isFirstAudioTrack`・`isLastAudioTrack` が正しいか（隣のトラックとの間違いや、CD-Extra での判定）。
- `Copy CRC` を写していないか。
- `(AR v1)` の値を `v2` に書いていないか（その逆も）。
