> **アーカイブ**: この文書は過去の記録で、今後は更新しない。Phase 5時点の記録で、その後削除された型・テストへの参照を含む。現在の状況は[STATUS.md](../STATUS.md)を参照すること。

# ArchiveOne プロジェクト状況サマリー

**最終更新日:** 2025年1月  
**プロジェクトステータス:** Phase 5 完了・コア機能実装済み

---

## 1. 実装済みフェーズ

### ? Phase 0: アーキテクチャ定義
- Clean Architecture構造確立
- .NET 10プロジェクト構成完了
- Result<T>型によるエラーハンドリング実装

### ? Phase 1: ドメインモデル
- `Disc`, `Track` recordの定義（不変オブジェクト）
- フレーム⇔時間変換ロジック実装
- 単体テスト完備

### ? Phase 2: リッピング・コア (PoC)
- Windows CD-ROM API統合（P/Invoke）
- `WindowsCdDriveAdapter` 実装
- `WindowsDriveDetectionService` 実装
- Native層（`NativeMethods.cs`, `CdromTocStructures.cs`）完成

### ? Phase 3: セキュア読み取り
- `SecureRipperService` 実装
- セクター単位リトライロジック
- C2エラー検知サポート
- エラーハンドリング完備

### ? Phase 4: パイプラインとエンコード
- `RippingPipeline` 実装（Producer-Consumer パターン）
- `IEncoder` インターフェース定義
- **実装済みエンコーダー:**
  - ? `WavEncoder` (非圧縮PCM)
  - ? `FlacEncoder` (可逆圧縮・圧縮レベル設定可能)
  - ? `Mp3Encoder` (非可逆圧縮・VBR/CBR/ABR対応)
- 並列エンコード機能実装済み
- 進捗報告機能実装済み

### ? Phase 5: WinUI 3 統合 (MVP)
- WinUI 3プロジェクト作成完了
- `MainViewModel` 実装（CommunityToolkit.Mvvm使用）
- `TrackViewModel` 実装
- `EncoderConfigViewModel` 実装
- MainWindow UI実装完了
  - ドライブ検出・選択
  - ディスク読み込み
  - トラック選択
  - エンコーダー設定（FLAC/MP3の詳細設定含む）
  - リッピング進捗表示
  - キャンセル機能
- DI統合完了

### ?? Phase 6: メタデータとUUID (未実装)
- MusicBrainz API統合（計画中）
- UUIDアンカーシステム（計画中）
- タグライブラリ統合（計画中）

---

## 2. プロジェクト構成

```
ArchiveOne/
├── ArchiveOne.Domain/          # ドメイン層（依存なし）
│   ├── Entities/              # Disc, Track
│   └── Common/                # Result<T>, Error
├── ArchiveOne.Application/     # アプリケーション層
│   ├── Interfaces/            # ICdDrive, IEncoder, IDriveDetectionService
│   ├── Services/              # SecureRipperService, RippingPipeline
│   └── UseCases/              # LoadDiscUseCase
├── ArchiveOne.Infrastructure/  # インフラ層
│   ├── Hardware/              # WindowsCdDriveAdapter, Native P/Invoke
│   └── Encoders/              # WavEncoder, FlacEncoder, Mp3Encoder
├── ArchiveOne.Presentation/    # UI層（WinUI 3）
│   ├── ViewModels/            # MainViewModel, TrackViewModel, EncoderConfigViewModel
│   ├── Converters/            # ValueConverters
│   ├── MainWindow.xaml        # メインUI
│   └── App.xaml               # アプリケーションエントリーポイント
├── ArchiveOne.ConsoleApp/      # コンソールアプリ（PoC・デバッグ用）
├── ArchiveOne.Tests/           # 単体テスト
└── docs/                       # ドキュメント
```

---

## 3. 技術スタック（実装済み）

| カテゴリ | 技術 | 状態 |
|---------|------|------|
| **Framework** | .NET 10 | ? |
| **UI** | WinUI 3 (Windows App SDK 1.8) | ? |
| **Architecture** | Clean Architecture | ? |
| **MVVM** | CommunityToolkit.Mvvm 8.3.2 | ? |
| **DI** | Microsoft.Extensions.DependencyInjection 10.0 | ? |
| **Logging** | Microsoft.Extensions.Logging 10.0 | ? |
| **Testing** | xUnit + NSubstitute + FluentAssertions | ? |
| **Native Interop** | P/Invoke with LibraryImport | ? |
| **Encoders** | WAV (FileStream), FLAC (libFLAC), MP3 (LAME) | ? |

---

## 4. 主要機能（実装済み）

### ? ドライブ管理
- CD/DVDドライブの自動検出
- ドライブ選択UI
- ディスク存在確認

### ? ディスク読み取り
- TOC（Table of Contents）読み取り
- トラック情報取得（番号、開始/終了フレーム、時間）
- オーディオ/データトラック識別

### ? セキュアリッピング
- セクター単位での読み取り
- エラー検知とリトライ
- C2エラーポインタサポート（ドライブ依存）
- 進捗報告

### ? マルチフォーマットエンコード
- **1回の読み取りで複数フォーマット同時出力**
- WAV（非圧縮）出力
- FLAC出力（圧縮レベル0-8設定可能、検証オプション付き）
- MP3出力（VBR/CBR/ABRモード、品質/ビットレート設定可能）
- 並列エンコード処理
- エンコーダー毎の進捗表示

### ? ユーザーインターフェース
- モダンなWinUI 3デザイン
- ドライブ検出ボタン
- トラック選択（一括選択/解除）
- 出力ディレクトリ選択
- エンコーダー設定パネル（展開/折りたたみ可能）
- 全体進捗バー
- リアルタイムステータス表示
- キャンセル機能

---

## 5. 未実装機能（Phase 6以降）

### ? メタデータ機能
- MusicBrainz APIからの情報取得
- ディスクID計算
- アーティスト/アルバム/トラック名自動取得
- カバーアート取得

### ? タグ書き込み
- ID3v2タグ（MP3）
- Vorbis Comment（FLAC）
- UUIDアンカー埋め込み

### ? AccurateRip検証
- AccurateRipデータベース照合
- リッピング精度確認

---

## 6. 実行方法

### コンソールアプリ（デバッグ用）
```bash
cd ArchiveOne.ConsoleApp
dotnet run
```

### WinUI 3アプリ
```bash
cd ArchiveOne.Presentation
dotnet run
```

または Visual Studio でF5実行

---

## 7. テスト実行

```bash
# 全テスト実行
dotnet test

# 特定プロジェクトのみ
dotnet test ArchiveOne.Tests
```

---

## 8. 外部エンコーダー

プロジェクトは以下の外部エンコーダーバイナリに依存します：

```
encoders/
├── flac/
│   └── flac.exe        # libFLAC 1.4.3
└── lame/
    └── lame.exe        # LAME 3.100
```

**注意:** これらのバイナリはリポジトリに含まれており、ビルド時に出力ディレクトリにコピーされます。

---

## 9. 既知の問題・制限事項

### ?? 現在の制限
1. **メタデータ未対応**: 手動でファイル名/タグ編集が必要
2. **AccurateRip未実装**: リッピング精度の客観的検証不可
3. **オフセット補正未実装**: ドライブ固有のオフセットが未考慮
4. **プリギャップ/HTOA未対応**: 隠しトラック抽出不可

### ?? バグ
- なし（現時点で重大なバグ報告なし）

---

## 10. 次のマイルストーン

### Phase 6: メタデータ統合
**目標:** 自動メタデータ取得とタグ書き込み

**タスク:**
1. MusicBrainz APIクライアント実装
2. DiscID計算ロジック実装
3. TagLib# 統合
4. UUID アンカーシステム実装
5. UI: メタデータ編集画面追加

**予想期間:** 2-3週間

---

## 11. 貢献者向け情報

### 開発環境
- Visual Studio 2022 (17.12以降)
- .NET 10 SDK
- Windows 11 (Windows 10 19041以降でも動作)

### コーディング規約
- Clean Architectureの依存性ルールを厳守
- Result<T>型を使用し、例外は使わない
- record型で不変オブジェクトを優先
- xUnitテストファースト開発

### ブランチ戦略
- `main`: 安定版
- `develop`: 開発ブランチ
- `feature/*`: 機能ブランチ
- `refactor/*`: リファクタリングブランチ

---

**プロジェクトステータス:** ?? アクティブ開発中  
**ライセンス:** MIT（予定）  
**メンテナー:** @kkana6624
