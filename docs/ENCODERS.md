# ArchiveOne エンコーダー詳細ガイド

**最終更新:** 2025年1月  
**対象バージョン:** Phase 5完了版

---

## 1. 概要

ArchiveOneは、複数の音声エンコーダーを使用して、1回のCD読み取りから複数フォーマットへの同時変換を実現します。

### サポート形式

| フォーマット | エンコーダー | 圧縮タイプ | 実装状態 |
|------------|------------|-----------|---------|
| **WAV** | .NET FileStream | 非圧縮 | ? 実装済み |
| **FLAC** | libFLAC 1.4.3 | 可逆圧縮 | ? 実装済み |
| **MP3** | LAME 3.100 | 非可逆圧縮 | ? 実装済み |
| AAC | 未定 | 非可逆圧縮 | ? Phase 6以降 |
| Opus | libopus | 非可逆圧縮 | ? Phase 8検討中 |

---

## 2. エンコーダー実装アーキテクチャ

### 2.1. インターフェース定義

> **注記（2026-12）**: 下記のシグネチャと本書のコード例（`Stream pcmStream`・`IProgress<double>`）は旧版のもの。現在の`IEncoder`は`EncoderName`・`EncodeAsync(byte[], …)`・`BeginStreamAsync`と`IEncoderStream`から成る。最新の定義は[ARCHITECTURE.md](ARCHITECTURE.md)の「7.1. インターフェース設計」と`ArchiveOne.Application/Interfaces/IEncoder.cs`を参照。

```csharp
// Application/Interfaces/IEncoder.cs
public interface IEncoder
{
    /// <summary>エンコーダー名</summary>
    string Name { get; }
    
    /// <summary>出力ファイル拡張子（例: ".flac"）</summary>
    string FileExtension { get; }
    
    /// <summary>
    /// PCMストリームをエンコードしてファイルに出力
    /// </summary>
    Task<Result> EncodeAsync(
        Stream pcmStream, 
        string outputPath, 
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
}
```

### 2.2. 実装クラス

```
Infrastructure/Encoders/
├── WavEncoder.cs                     # WAVエンコーダー（Native）
├── WavEncoderStream.cs               # WAVのストリーミング書き込み
├── WavHeader.cs                      # WAVヘッダー生成
├── ExternalProcessEncoder.cs         # 外部プロセス型エンコーダーの共通基底
├── ExternalProcessEncoderStream.cs   # FLAC・MP3共通のProcessラッパー（ストリーミング）
├── ProcessOutputPump.cs              # 外部プロセスの標準出力・標準エラーの常時読み出し
├── FlacEncoder.cs                    # FLACエンコーダー（flac.exe）
└── Mp3Encoder.cs                     # MP3エンコーダー（lame.exe）
```

---

## 3. WAVエンコーダー

### 3.1. 実装方式
- **.NET FileStreamによる直接書き込み**
- 外部依存なし
- 最高速（オーバーヘッドなし）

### 3.2. 技術詳細

**フォーマット:** PCM (Pulse Code Modulation)  
**サンプルレート:** 44,100 Hz (CD標準)  
**ビット深度:** 16-bit  
**チャンネル:** 2 (Stereo)

**ファイル構造:**
```
RIFF Header (12 bytes)
├── "RIFF" (4 bytes)
├── File Size - 8 (4 bytes)
└── "WAVE" (4 bytes)

Format Chunk (24 bytes)
├── "fmt " (4 bytes)
├── Chunk Size: 16 (4 bytes)
├── Audio Format: 1 (PCM) (2 bytes)
├── Channels: 2 (2 bytes)
├── Sample Rate: 44100 (4 bytes)
├── Byte Rate: 176400 (4 bytes)
├── Block Align: 4 (2 bytes)
└── Bits Per Sample: 16 (2 bytes)

Data Chunk
├── "data" (4 bytes)
├── Data Size (4 bytes)
└── PCM Samples (variable)
```

### 3.3. 使用例

```csharp
var encoder = new WavEncoder();
using var pcmStream = GetPcmStream();
var result = await encoder.EncodeAsync(
    pcmStream, 
    @"C:\Output\track01.wav",
    progress: new Progress<double>(p => Console.WriteLine($"{p:P}"))
);
```

---

## 4. FLACエンコーダー

### 4.1. 実装方式
- **外部バイナリ（flac.exe）を使用**
- Process経由でstdinにPCMデータをパイプ
- 非同期ストリーミング処理

### 4.2. 技術詳細

**バージョン:** libFLAC 1.4.3  
**ライセンス:** BSD License  
**配置場所:** `encoders/flac.exe`

**依存DLL（必須）:**
- `libFLAC.dll` - FLACコアライブラリ
- これらのDLLがないとflac.exeは起動しません

### 4.3. エンコーダー設定

#### 圧縮レベル

| レベル | 速度 | 圧縮率 | 用途 |
|--------|------|--------|------|
| 0 | 最速 | 約70% | テスト用 |
| 1-4 | 高速 | 約75-85% | 一般用途 |
| **5** | **標準** | **約87%** | **デフォルト（推奨）** |
| 6-7 | 低速 | 約88-89% | 高圧縮 |
| 8 | 最遅 | 約89-90% | アーカイブ用 |

**注:** 圧縮率はCD音声データ（PCM）との比較

#### 検証オプション

- `--verify`: エンコード後に即座にデコードして元データと一致確認
- 品質保証のため、アーカイブ用途では有効化推奨
- 処理時間が約2倍になる

### 4.4. コマンドライン引数

```bash
flac.exe --silent --force --compression-level-5 --verify - -o "output.flac"
```

**引数説明:**
- `--silent`: 進捗表示を抑制
- `--force`: 既存ファイルを上書き
- `--compression-level-N`: 圧縮レベル（0-8）
- `--verify`: エンコード後検証
- `-`: stdinから入力
- `-o "output.flac"`: 出力ファイル指定

### 4.5. 使用例

```csharp
var encoder = new FlacEncoder(compressionLevel: 5, verify: true);
using var pcmStream = GetPcmStream();
var result = await encoder.EncodeAsync(
    pcmStream, 
    @"C:\Output\track01.flac",
    progress: new Progress<double>(p => Console.WriteLine($"{p:P}"))
);
```

---

## 5. MP3エンコーダー

### 5.1. 実装方式
- **外部バイナリ（lame.exe）を使用**
- Process経由でstdinにPCMデータをパイプ
- 非同期ストリーミング処理

### 5.2. 技術詳細

**バージョン:** LAME 3.100  
**ライセンス:** LGPL  
**配置場所:** `encoders/lame.exe`

### 5.3. エンコーディングモード

#### CBR (Constant Bit Rate) - 固定ビットレート

| ビットレート | 品質 | ファイルサイズ | 用途 |
|------------|------|--------------|------|
| 128 kbps | 低 | 約11% | ストリーミング・低容量 |
| 192 kbps | 中 | 約17% | 一般的なMP3 |
| 256 kbps | 高 | 約22% | 高品質 |
| **320 kbps** | **最高** | **約28%** | **CD並み品質（推奨）** |

#### VBR (Variable Bit Rate) - 可変ビットレート

| 品質設定 | 平均ビットレート | ファイルサイズ | 品質 |
|---------|---------------|--------------|------|
| V9 | 約65 kbps | 約6% | 最低 |
| V6 | 約115 kbps | 約10% | 低 |
| V4 | 約165 kbps | 約15% | 中 |
| **V2** | **約190 kbps** | **約17%** | **高（推奨）** |
| V0 | 約245 kbps | 約22% | 最高 |

**VBRの利点:**
- 複雑な音声部分は高ビットレート、シンプルな部分は低ビットレート
- CBRより効率的（同じファイルサイズでより高品質）

#### ABR (Average Bit Rate) - 平均ビットレート

- VBRの変種で、目標平均ビットレートを指定
- ファイルサイズが予測しやすい
- 例: ABR 192 kbps

### 5.4. コマンドライン引数

#### CBR 320 kbps
```bash
lame.exe --silent -b 320 - "output.mp3"
```

#### VBR V2
```bash
lame.exe --silent -V 2 - "output.mp3"
```

#### ABR 192 kbps
```bash
lame.exe --silent --abr 192 - "output.mp3"
```

**引数説明:**
- `--silent`: 進捗表示を抑制
- `-b N`: CBRビットレート（kbps）
- `-V N`: VBR品質（0-9、0が最高品質）
- `--abr N`: ABR目標ビットレート（kbps）
- `-`: stdinから入力（raw PCM）
- `"output.mp3"`: 出力ファイル

### 5.5. 使用例

```csharp
// CBR 320 kbps
var encoder = new Mp3Encoder(
    mode: Mp3EncodingMode.CBR,
    bitrate: 320
);

// VBR V2
var encoder = new Mp3Encoder(
    mode: Mp3EncodingMode.VBR,
    quality: 2
);

// ABR 192 kbps
var encoder = new Mp3Encoder(
    mode: Mp3EncodingMode.ABR,
    bitrate: 192
);

using var pcmStream = GetPcmStream();
var result = await encoder.EncodeAsync(
    pcmStream, 
    @"C:\Output\track01.mp3"
);
```

---

## 6. エンコーダーのセットアップ

### 6.1. 必要なファイル

```
ArchiveOne/
├── ArchiveOne.exe
└── encoders/
    ├── flac.exe              # FLAC本体
    ├── libFLAC.dll           # FLAC依存DLL（必須）
    └── lame.exe              # LAME本体
```

### 6.2. ダウンロードリンク

#### FLAC 1.4.3
- **公式サイト:** https://xiph.org/flac/download.html
- **Windows 64-bit:** https://ftp.osuosl.org/pub/xiph/releases/flac/

#### LAME 3.100
- **公式サイト:** https://lame.sourceforge.io/
- **Rarewares (最適化ビルド):** https://www.rarewares.org/mp3-lame-bundle.php

### 6.3. セットアップ手順

```powershell
# 1. encodersディレクトリ作成
mkdir encoders

# 2. FLACファイルをコピー（DLLも含む）
Copy-Item "path\to\flac.exe" encoders\
Copy-Item "path\to\libFLAC.dll" encoders\

# 3. LAMEファイルをコピー
Copy-Item "path\to\lame.exe" encoders\

# 4. 配置確認
dir encoders\
```

### 6.4. バージョン確認

```powershell
.\encoders\flac.exe --version
# 出力: flac 1.4.3

.\encoders\lame.exe --version
# 出力: LAME 64bits version 3.100
```

---

## 7. パフォーマンス比較

### 7.1. エンコード速度（相対値）

| エンコーダー | 相対速度 | 備考 |
|------------|---------|------|
| WAV | 1.0x（最速） | コピーのみ、オーバーヘッドなし |
| FLAC (Level 5) | 約0.3x | CPU負荷中程度 |
| MP3 CBR 320 | 約0.4x | CPU負荷低 |
| MP3 VBR V2 | 約0.35x | CPU負荷中 |

**測定環境:** Intel Core i7-10700K, 16GB RAM, SSD

### 7.2. ファイルサイズ比較（5分のCD音声）

| フォーマット | ファイルサイズ | 圧縮率 |
|------------|--------------|--------|
| **WAV (PCM)** | 約50 MB | 100% (基準) |
| **FLAC (Level 5)** | 約25-30 MB | 約50-60% |
| **MP3 CBR 320** | 約12 MB | 約24% |
| **MP3 VBR V2** | 約10 MB | 約20% |

---

## 8. トラブルシューティング

### 8.1. エンコーダーが見つからない

**エラー:** `flac.exe not found. Please ensure...`

**原因:**
- エンコーダーバイナリが配置されていない
- ファイル名が間違っている（大文字小文字区別あり）

**解決策:**
1. `encoders/` ディレクトリが存在するか確認
2. `flac.exe` または `lame.exe` が正しく配置されているか確認
3. ファイル名が正確か確認（`FLAC.exe` ではなく `flac.exe`）

### 8.2. FLACエンコーディングが失敗する

**エラー:** `FLAC encoding failed: パイプは終了しました。`

**原因:** DLL依存関係の不足

**解決策:**
1. `libFLAC.dll` が `encoders/` に配置されているか確認
2. DLLとflac.exeのバージョンが一致しているか確認
3. Windows Defenderやウイルス対策ソフトがブロックしていないか確認

### 8.3. MP3エンコーディングが失敗する

**原因:**
- lame.exeのバージョンが古い
- ディスク容量不足
- 書き込み権限がない

**解決策:**
1. lame.exeを最新版に更新
2. ディスク容量を確認
3. 出力ディレクトリの書き込み権限を確認

### 8.4. パフォーマンスが遅い

**原因:**
- CPUリソース不足
- ディスクI/O遅延
- ウイルス対策ソフトのスキャン

**解決策:**
1. 他のアプリケーションを閉じてCPUリソースを確保
2. SSDへの出力を推奨（HDDは遅い）
3. エンコーダーバイナリをウイルス対策の除外リストに追加

---

## 9. ライセンス情報

### FLAC
- **ライセンス:** BSD License
- **商用利用:** ? 可能
- **再配布:** ? 可能
- **ソースコード:** https://github.com/xiph/flac

### LAME
- **ライセンス:** LGPL (GNU Lesser General Public License)
- **商用利用:** ? 可能（LGPLに従う）
- **再配布:** ? 可能（LGPLに従う）
- **ソースコード:** https://lame.sourceforge.io/

**注意:**
- LAMEはLGPLライセンスのため、バイナリを改変した場合はソースコード公開義務あり
- ArchiveOneはLAMEを外部プロセスとして呼び出すのみのため、ArchiveOne自体はLGPL適用外

---

## 10. 推奨設定

### 用途別推奨設定

#### アーカイブ用（長期保存）
```
? WAV: 非圧縮（バックアップ）
? FLAC: Level 8, verify有効（可逆圧縮マスター）
```

#### 日常使用
```
? FLAC: Level 5（バランス重視）
? MP3: VBR V2（ポータブル機器用）
```

#### スマートフォン/ストリーミング
```
? MP3: CBR 192 kbps または VBR V4
```

#### 最高品質重視
```
? FLAC: Level 5-8（可逆）
? MP3: CBR 320 kbps（非可逆最高品質）
```

---

## 11. 参考リンク

- **FLAC公式:** https://xiph.org/flac/
- **LAME公式:** https://lame.sourceforge.io/
- **Rarewares (エンコーダービルド):** https://www.rarewares.org/
- **HydrogenAudio (エンコーダー情報):** https://wiki.hydrogenaud.io/

---

**最終更新:** 2025年1月  
**ArchiveOneバージョン:** Phase 5完了版  
**配布版:** FLAC 1.4.3 & LAME 3.100
