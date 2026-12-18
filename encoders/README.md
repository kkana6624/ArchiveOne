# ArchiveOne External Encoders

このディレクトリには、ArchiveOneが使用する外部エンコーダーバイナリを配置します。

## ?? 必要なエンコーダー

### 1. FLAC (Free Lossless Audio Codec)

**推奨バージョン**: FLAC 1.5.0 (2024-11-29)

**ダウンロード**:
- 公式サイト: https://xiph.org/flac/download.html
- Windows版: https://ftp.osuosl.org/pub/xiph/releases/flac/flac-1.5.0-win.zip

**配置場所**:
```
encoders/flac.exe
encoders/libFLAC.dll       ← 必須！
encoders/libFLAC++.dll     ← 必須！
```

**?? 重要**: FLACはDLL依存関係があります。以下のファイルをすべて配置してください：
- `flac.exe` - エンコーダー本体
- `libFLAC.dll` - FLAC コアライブラリ
- `libFLAC++.dll` - FLAC C++ライブラリ

**ライセンス**: libFLAC.dll / libFLAC++.dll は Xiph.Org の BSD 系ライセンス、flac.exe は GPL-2.0 以降（「ライセンス情報」を参照）

**バージョン確認**:
```powershell
.\flac.exe --version
```

---

### 2. LAME (LAME Ain't an MP3 Encoder)

**推奨バージョン**: LAME 3.100.1 (2020-04-09)

**ダウンロード**:
- 公式サイト: https://lame.sourceforge.io/
- Windows版: https://www.rarewares.org/mp3-lame-bundle.php

**配置場所**:
```
encoders/lame.exe
```

**ライセンス**: LGPL-2.0 以降（「ライセンス情報」を参照）

**バージョン確認**:
```powershell
.\lame.exe --version
```

---

## ?? ディレクトリ構造

```
ArchiveOne/
├── ArchiveOne.exe
├── encoders/
│   ├── flac.exe          ← FLAC公式バイナリ
│   ├── libFLAC.dll       ← FLAC依存DLL ??必須
│   ├── libFLAC++.dll     ← FLAC依存DLL ??必須
│   ├── lame.exe          ← LAME公式バイナリ
│   ├── licenses/         ← 同梱バイナリのライセンス文書
│   ├── README.md         ← このファイル
│   └── VERSION.md        ← バージョン情報
└── ...
```

---

## ?? エンコーダー検索順序

ArchiveOneは以下の順序でエンコーダーを検索します:

1. **`encoders/`ディレクトリ** (推奨)
2. **アプリケーションディレクトリ**
3. **システムPATH**

### 推奨配置方法

```powershell
# 1. encodersディレクトリを作成
mkdir encoders

# 2. FLACファイルをコピー（?? DLLも必要）
copy path\to\flac-1.5.0-win\Win64\flac.exe encoders\
copy path\to\flac-1.5.0-win\Win64\libFLAC.dll encoders\
copy path\to\flac-1.5.0-win\Win64\libFLAC++.dll encoders\

# 3. lame.exeをコピー
copy path\to\lame.exe encoders\

# 4. 配置確認
dir encoders\
```

---

## ?? カスタムエンコーダー

### より新しいバージョンへの更新

1. 新しいバージョンのエンコーダーをダウンロード
2. `encoders/`ディレクトリの既存ファイルを置き換え
   - **FLAC**: flac.exe + DLL両方を更新
   - **LAME**: lame.exe のみ
3. ArchiveOneを再起動

### 異なるエンコーダーの使用

**例: QAAC (Apple AAC Encoder) を使用したい場合**

将来的に、以下のようなカスタマイゼーションが可能になる予定です:

```json
// settings.json (将来実装予定)
{
  "encoders": {
    "aac": {
      "executable": "encoders/qaac64.exe",
      "arguments": "--tvbr 127 - -o \"{output}\""
    }
  }
}
```

---

## ?? クイックスタート

### 自動セットアップスクリプト（FLACのみ）

```powershell
# Setup-Encoders.ps1 を実行
.\Setup-Encoders.ps1
```

**注意**: このスクリプトはFLACを自動ダウンロードしますが、LAMEは手動でダウンロードする必要があります。

### 手動セットアップ

#### FLAC 1.5.0
```powershell
# 1. ダウンロード
$flacUrl = "https://ftp.osuosl.org/pub/xiph/releases/flac/flac-1.5.0-win.zip"
Invoke-WebRequest -Uri $flacUrl -OutFile flac.zip

# 2. 解凍
Expand-Archive flac.zip -DestinationPath temp

# 3. ファイルをコピー（?? DLLも含む）
Copy-Item temp\flac-1.5.0-win\Win64\flac.exe encoders\
Copy-Item temp\flac-1.5.0-win\Win64\*.dll encoders\

# 4. 後片付け
Remove-Item temp -Recurse
Remove-Item flac.zip
```

#### LAME 3.100.1
```powershell
# LAMEは手動ダウンロードが推奨
# https://www.rarewares.org/mp3-lame-bundle.php からダウンロード
# lame.exe を encoders\ にコピー
```

### 動作確認

```powershell
# エンコーダーが正しく配置されているか確認
.\encoders\flac.exe --version
.\encoders\lame.exe --version
```

---

## ?? 推奨設定

### FLAC設定

| 圧縮レベル | 速度 | 圧縮率 | 推奨用途 |
|-----------|------|--------|---------|
| `-0` | 最速 | 低 | テスト用 |
| `-5` | 標準 | 中 | **推奨** (デフォルト) |
| `-8` | 最遅 | 高 | アーカイブ用 |

**実測圧縮率**: 約87-88% (CD音質データ)

### MP3設定

| モード | ビットレート | 品質 | ファイルサイズ |
|--------|-------------|------|--------------|
| CBR 128 kbps | 固定 | 中 | 小 |
| CBR 192 kbps | 固定 | 高 | 中 |
| **CBR 320 kbps** | 固定 | **最高** | 大 (推奨) |
| VBR V2 | 可変 | 最高 | 中 |

---

## ?? トラブルシューティング

### エンコーダーが見つからない

**エラー**: `flac.exe not found. Please ensure flac.exe is in the 'encoders' directory...`

**解決方法**:
1. `encoders/`ディレクトリが存在するか確認
2. `flac.exe`が正しく配置されているか確認
3. ファイル名が正確か確認 (`FLAC.exe`ではなく`flac.exe`)

### FLACエンコーディングが失敗する

**エラー**: `FLAC encoding failed: パイプは終了しました。`

**原因**: DLL依存関係の不足

**解決方法**:
1. `libFLAC.dll`と`libFLAC++.dll`が`encoders/`に配置されているか確認
2. 両方のDLLがflac.exeと同じディレクトリにあることを確認
3. DLLのバージョンがflac.exeと一致しているか確認

### MP3エンコーディングが失敗する

**原因**:
- lame.exeのバージョンが古い
- ディスク容量不足
- 書き込み権限がない

**解決方法**:
1. lame.exeを最新版に更新
2. ディスク容量を確認
3. 出力先ディレクトリの書き込み権限を確認

---

## ?? ライセンス情報

同梱バイナリのライセンス文書は `encoders/licenses/` にあります。いずれも上流の配布物からそのまま複製したものです。
ルートの `LICENSE`（MIT）は ArchiveOne 本体のライセンスで、これらのバイナリには適用されません。

| バイナリ | ライセンス | ライセンス文書 |
|---------|-----------|---------------|
| `flac.exe` | GNU GPL 2.0 以降 | `licenses/FLAC-COPYING.GPL.txt` |
| `libFLAC.dll` | Xiph.Org の BSD 系ライセンス | `licenses/FLAC-COPYING.Xiph.txt` |
| `libFLAC++.dll` | Xiph.Org の BSD 系ライセンス | `licenses/FLAC-COPYING.Xiph.txt` |
| `lame.exe` | GNU LGPL 2.0 以降 | `licenses/LAME-COPYING.txt` |

### 利用形態
ArchiveOne はこれらのバイナリを別プロセスとして起動し、標準入出力でデータを受け渡すだけです。ArchiveOne 本体にはリンクしていません。

### 出典
- `FLAC-COPYING.Xiph.txt` / `FLAC-COPYING.GPL.txt`: xiph/flac のタグ `1.5.0`（コミット `1507800de4b70e21be71f38caa0d9079d0bc6e45`）の `COPYING.Xiph` / `COPYING.GPL`
  - https://github.com/xiph/flac/blob/1.5.0/COPYING.Xiph
  - https://github.com/xiph/flac/blob/1.5.0/COPYING.GPL
  - 公式 Windows 版 `flac-1.5.0-win.zip` に同梱の同名ファイルとも同一です。`encoders/` の 3 ファイルは、この zip の `Win64` にあるものと SHA256 が一致します。
  - どのファイルがどのライセンスかは、FLAC 1.5.0 の `README.md` に従っています（ライブラリは COPYING.Xiph、その他のプログラムは COPYING.GPL、文書は COPYING.FDL）。FLAC の文書は同梱しないため、`COPYING.FDL` と `COPYING.LGPL` は含めていません。
- `LAME-COPYING.txt`: LAME 3.100 のソース配布物 `lame-3.100.tar.gz` の `COPYING`（GNU Library General Public License version 2）
  - https://sourceforge.net/projects/lame/files/lame/3.100/
  - `lame.exe` は Rarewares の LAME 3.100.1 ビルドです。SourceForge の LAME のファイル一覧には 3.100.1 のソース配布物がないため、ベースの 3.100 のものを使っています。

### ソースコード
- **FLAC 1.5.0**: https://github.com/xiph/flac/tree/1.5.0
- **LAME 3.100**: https://sourceforge.net/projects/lame/files/lame/3.100/

---

## ?? 参考リンク

- **FLAC公式**: https://xiph.org/flac/
- **LAME公式**: https://lame.sourceforge.io/
- **Rarewares (エンコーダービルド)**: https://www.rarewares.org/
- **HydrogenAudio (エンコーダー情報)**: https://wiki.hydrogenaud.io/

---

**最終更新**: 2025年1月  
**ArchiveOne バージョン**: Phase 7.1 & 7.2 完了  
**配置状況**: ? FLAC 1.5.0 (+ DLL) & LAME 3.100.1
