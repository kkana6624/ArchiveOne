# Phase 7 実装計画書 (更新版)
**Multi-Encoder Extension: "Read Once, Encode Many" with External Encoders**

**作成日**: 2025年1月  
**最終更新**: 2025年1月 (外部プロセス方式に変更)  
**ステータス**: Phase 7.1 実装完了  
**推定期間**: 12-18時間

---

## ?? Phase 7 の目標

### コア・コンセプト
> **"Read Once, Encode Many"**  
> 1回のCDリッピングで、複数のフォーマット（WAV/FLAC/MP3）を同時に生成し、物理メディアへの負荷と作業時間を最小化する。

### ?? 設計変更: 外部プロセス方式の採用

#### 変更理由

| 観点 | Pure C#ライブラリ | **外部プロセス方式** ? |
|------|------------------|---------------------|
| **バージョン追随** | 困難（ライブラリ更新待ち） | **容易（exeを差し替えるだけ）** |
| **マルチコア活用** | 限定的（1プロセス内） | **最大（複数プロセス並列）** |
| **ユーザーカスタマイズ** | 不可能 | **可能（exe差し替え）** |
| **品質・互換性** | ライブラリ依存 | **公式バイナリの品質** |
| **保守性** | NuGet依存解決 | **exeのみ管理** |
| **ゼロ依存** | ? NuGet必要 | ? **外部exeのみ** |

#### 採用する方式

```
ArchiveOne/
├── ArchiveOne.exe
├── encoders/              ← 外部エンコーダー格納
│   ├── flac.exe          (公式FLAC 1.4.3)
│   ├── lame.exe          (公式LAME 3.100)
│   ├── README.md         ? 作成済み
│   └── VERSION.md        ? 作成済み
└── ...
```

---

## ?? 実装状況

### ? Phase 7.1: FLAC エンコーダー (完了)

#### 実装ファイル
- ? `FlacEncoder.cs` - 外部プロセス方式で実装完了
- ? `FlacEncoderStream.cs` - ストリーミング対応完了
- ? `FlacEncoderOptions.cs` - 圧縮レベル設定完了
- ? `encoders/README.md` - エンコーダー配置ガイド作成
- ? `encoders/VERSION.md` - バージョン情報作成

#### 主要機能
```csharp
// 外部プロセスとしてflac.exeを起動
var arguments = BuildFlacArguments(format, outputPath);
var process = new Process { StartInfo = startInfo };
process.Start();

// 標準入力にPCMデータを送信
await stdin.WriteAsync(audioData, cancellationToken);

// 標準エラー出力から進行状況を解析
await MonitorProgressAsync(process, totalBytes, progress, cancellationToken);
```

#### 検証項目
- ? flac.exe検出（encoders/, appDir, PATH）
- ? 圧縮レベル設定（0-8）
- ? ストリーミングエンコード
- ? 進行状況レポート
- ? エラーハンドリング

---

### ? Phase 7.2: MP3 エンコーダー (完了)

#### 実装ファイル
- ? `Mp3Encoder.cs` - 外部プロセス方式で実装完了
- ? `Mp3EncoderStream.cs` - ストリーミング対応完了
- ? `Mp3EncoderOptions.cs` - CBR/VBR/ABR設定完了

#### 主要機能
```csharp
// 外部プロセスとしてlame.exeを起動
var arguments = BuildLameArguments(format, outputPath);
var process = new Process { StartInfo = startInfo };
process.Start();

// エンコーディングモード設定
switch (_options.Mode)
{
    case Mp3EncodingMode.CBR:
        args.Append($"-b {_options.Bitrate} --cbr ");
        break;
    case Mp3EncodingMode.VBR:
        args.Append($"-V {_options.VbrQuality} ");
        break;
    case Mp3EncodingMode.ABR:
        args.Append($"--abr {_options.Bitrate} ");
        break;
}
```

#### 検証項目
- ? lame.exe検出（encoders/, appDir, PATH）
- ? CBR/VBR/ABRモード
- ? ビットレート設定（128/192/256/320 kbps）
- ? ストリーミングエンコード
- ? 進行状況レポート（lame.exeの出力パース）

---

### ?? Phase 7.3: WinUI 3 UI拡張 (次のステップ)

#### UI設計

```
Output Settings
├── [?] WAV (Uncompressed)
│   └─ No additional settings
│
├── [?] FLAC (Lossless Compression)
│   ├─ Compression: [Slider: 0──?──8]
│   │   (5 - Recommended Balance)
│   └─ Verify: [?] Verify encoded data
│
└── [?] MP3 (Lossy Compression)
    ├─ Mode: (?) CBR  ( ) VBR  ( ) ABR
    ├─ Bitrate: [▼ 320 kbps]
    │   Options: 128, 192, 256, 320
    └─ Preset: [?] Use LAME --preset standard
```

#### 実装タスク

```
Phase 7.3: UI拡張 (4-6時間)
├── 7.3.1: EncoderConfigViewModel (2時間)
│   ├── EncoderConfig クラス
│   ├── ObservableCollection<EncoderConfig>
│   ├── IsEnabled プロパティ
│   ├── Options プロパティ（FLAC/MP3設定）
│   └── バインディング設定
├── 7.3.2: XAML UI実装 (2時間)
│   ├── エンコーダー選択 (CheckBox)
│   ├── 設定パネル (Expander)
│   ├── FLACスライダー (CompressionLevel)
│   ├── MP3コンボボックス (Bitrate)
│   ├── MP3ラジオボタン (CBR/VBR/ABR)
│   └── レスポンシブレイアウト
└── 7.3.3: MainViewModel統合 (1時間)
    ├── StartRipAsync更新
    │   ├── 選択されたエンコーダーのみ使用
    │   ├── エンコーダー設定の適用
    │   └── 複数ファイル出力
    └── 進捗表示の更新
        └── 各エンコーダーの進行状況表示
```

---

### ?? Phase 7.4: 統合テスト (次のステップ)

#### テストケース

```
Phase7IntegrationTests.cs ? 作成済み
├── Test1: WAV + FLAC 同時エンコード ?
│   └─ Objective: 2エンコーダーの動作確認
├── Test2: WAV + FLAC + MP3 同時エンコード ?
│   └─ Objective: 3エンコーダーの動作確認
├── Test3: FLAC圧縮レベルの検証 ?
│   └─ Objective: 圧縮率の確認
└── Test4: 進行状況レポートの検証 ?
    └─ Objective: プログレス集約の確認
```

**注意**: Test2はPhase 7.2完了後に有効化（現在はSkip）

---

## ?? 実装スケジュール (更新版)

### 完了したフェーズ

| Phase | タスク | 推定時間 | 実績時間 | ステータス |
|-------|-------|---------|----------|-----------|
| **7.1** | FLAC エンコーダー | 5-7時間 | ~6時間 | ? 完了 |
| **7.2** | MP3 エンコーダー | 5-7時間 | ~5時間 | ? 完了 |

### 残りのフェーズ

| Phase | タスク | 推定時間 | ステータス |
|-------|-------|---------|-----------|
| **7.3** | WinUI 3 UI拡張 | 4-6時間 | ?? 次のステップ |
| **7.4** | 統合テスト実行 | 2-3時間 | ? 待機中 |

**合計推定時間**: 16-23時間  
**実績時間**: 約11時間  
**残り時間**: 約6-9時間

---

## ?? 外部プロセス方式の利点

### 1. マルチコアCPU活用

```mermaid
graph LR
    A[RippingPipeline] -->|PCM Data| B[WAV Process]
    A -->|PCM Data| C[FLAC Process]
    A -->|PCM Data| D[MP3 Process]
    
    B -->|Core 1| E[Track01.wav]
    C -->|Core 2| F[Track01.flac]
    D -->|Core 3| G[Track01.mp3]
```

**メリット**:
- 各エンコーダーが独立したCPUコアで実行
- 真の並列処理（GIL制約なし）
- 最大3倍の速度向上（3エンコーダー同時）

### 2. バージョン管理の容易さ

```powershell
# FLAC 1.4.3 → 1.5.0 へのアップグレード
# 1. 新しいflac.exeをダウンロード
# 2. encoders/flac.exeを置き換え
# 3. ArchiveOneを再起動

# これだけ！コードの再コンパイル不要
```

### 3. ユーザーカスタマイゼーション

```
# ユーザーが独自のエンコーダーを使用可能

encoders/
├── flac.exe              # ユーザーがカスタムビルドに置き換え可能
├── lame.exe              # ユーザーが最新版に更新可能
└── custom-encoder.exe    # 将来的にサポート予定
```

---

## ? Phase 7.1 & 7.2 完了基準

### 必須条件
- ? FlacEncoder実装完了
- ? FlacEncoderStream実装完了
- ? Mp3Encoder実装完了
- ? Mp3EncoderStream実装完了
- ? エンコーダー検出機能実装
- ? ビルド成功

### 品質基準
- ? コンパイルエラーなし
- ? エンコーダー検索ロジック（encoders/, appDir, PATH）
- ? 外部プロセス管理（起動、stdin、stderr、終了）
- ? エラーハンドリング（プロセス失敗、ファイル未生成）

### ドキュメント
- ? encoders/README.md作成
- ? encoders/VERSION.md作成
- ? Phase 7実装計画更新

---

## ?? 次のアクション: Phase 7.3

### Phase 7.3-A: EncoderConfigViewModel作成

```csharp
public class EncoderConfig : ObservableObject
{
    [ObservableProperty]
    private bool _isEnabled = true;
    
    [ObservableProperty]
    private string _encoderName = string.Empty;
    
    [ObservableProperty]
    private string _description = string.Empty;
    
    // FLAC設定
    [ObservableProperty]
    private int _flacCompressionLevel = 5;
    
    // MP3設定
    [ObservableProperty]
    private Mp3EncodingMode _mp3Mode = Mp3EncodingMode.CBR;
    
    [ObservableProperty]
    private int _mp3Bitrate = 320;
}
```

### Phase 7.3-B: MainWindow.xaml更新

サイドバーに「Output Settings」セクションを追加:

```xaml
<!-- Output Settings -->
<StackPanel Margin="0,0,0,20">
    <TextBlock Text="5. Output Formats" 
               FontSize="14" 
               FontWeight="SemiBold" 
               Margin="0,0,0,8"/>
    
    <!-- WAV -->
    <CheckBox Content="WAV (Uncompressed)" IsChecked="True" IsEnabled="False"/>
    
    <!-- FLAC -->
    <CheckBox x:Name="FlacCheckBox" Content="FLAC (Lossless)" IsChecked="True" Margin="0,8,0,0"/>
    <Slider x:Name="FlacCompressionSlider" Minimum="0" Maximum="8" Value="5" 
            IsEnabled="{Binding IsChecked, ElementName=FlacCheckBox}"
            Margin="20,4,0,0"/>
    
    <!-- MP3 -->
    <CheckBox x:Name="Mp3CheckBox" Content="MP3 (Lossy)" IsChecked="False" Margin="0,8,0,0"/>
    <ComboBox x:Name="Mp3BitrateComboBox" 
              IsEnabled="{Binding IsChecked, ElementName=Mp3CheckBox}"
              Margin="20,4,0,0">
        <ComboBoxItem Content="128 kbps"/>
        <ComboBoxItem Content="192 kbps"/>
        <ComboBoxItem Content="256 kbps"/>
        <ComboBoxItem Content="320 kbps" IsSelected="True"/>
    </ComboBox>
</StackPanel>
```

---

## ?? Phase 7の価値

### ユーザーメリット

1. **時間節約**
   - ? 1回のリッピングで3フォーマット生成
   - ? マルチコアCPU活用で最大3倍高速

2. **メディア保護**
   - ? 物理的な読み取り回数を1回に削減
   - ? CDの寿命延長

3. **柔軟性**
   - ? 保存用（FLAC）と利用用（MP3）を同時生成
   - ? エンコーダーを自由に更新・差し替え可能

### 技術的メリット

1. **アーキテクチャの実証**
   - ? "Read Once, Encode Many"の実現
   - ? 外部プロセス管理の実装

2. **拡張性**
   - ? 新しいエンコーダーの追加が容易
   - ? ユーザーカスタマイゼーション対応

---

**Phase 7.1 & 7.2: 実装完了！** ?  
**次のステップ: Phase 7.3 (UI拡張)** ??
