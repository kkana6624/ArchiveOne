# CD Ripping Library 技術選定記録 (ADR: Architecture Decision Record)

## ステータス
? **承認済み** - 2025年1月（Phase 2 Step 2.1）

---

## コンテキスト

ArchiveOneプロジェクトでは、CDからの高精度リッピングを実現する必要がある。
以下の要件を満たすライブラリまたは実装方式を選定する必要があった：

### 必須要件
1. C2エラー検知によるセキュアリッピング
2. AccurateRip照合対応
3. .NET 10との互換性
4. Windows環境での動作保証
5. 長期的な保守性

---

## 検討した選択肢

### Option 1: CUETools.NET
**概要:** C#製のCDリッピングライブラリ

**メリット:**
- ? セキュアリッピング機能が充実
- ? AccurateRip統合済み
- ? EACクローンとして実績あり

**デメリット:**
- ? **公式NuGetリポジトリに存在しない**
- ? バージョン2.2.4が入手不可（最新は1.0.2で機能不足）
- ? 2015年以降、アクティブな開発停止
- ? .NET 10対応が不透明

**判定:** ? **却下** - 入手性と保守性の問題

---

### Option 2: LibCdio (.NET Wrapper)
**概要:** GNUのlibcdioのC#バインディング

**メリット:**
- ? クロスプラットフォーム対応
- ? 高精度・安定性

**デメリット:**
- ? 公式.NETバインディングが不完全
- ? 自前でラッパー作成が必要
- ? AccurateRip統合が別途必要
- ? 実装コストが高い

**判定:** ? **却下** - 実装コストと保守負担

---

### Option 3: Windows CD-ROM API (P/Invoke直接呼び出し)
**概要:** Windows標準のIOCTL APIをP/Invoke経由で利用

**メリット:**
- ? Windows標準APIなので長期サポート保証
- ? .NET 10完全対応（`LibraryImport`活用）
- ? ゼロ外部依存（NuGetパッケージ不要）
- ? パフォーマンス最適（ネイティブ直接呼び出し）
- ? AOTコンパイル対応

**デメリット:**
- ?? セキュアリッピング機能を自前実装（Phase 3で対応）
- ?? Windows専用（要件では問題なし）

**判定:** ? **採用** - 長期保守性と技術的優位性

---

## 決定事項

**採用技術:** Windows CD-ROM API (IOCTL) via P/Invoke

### 実装方針
1. **Native層の分離**
   - `Infrastructure/Hardware/Native/` 配下にP/Invoke層を集約
   - `NativeMethods.cs`: Windows API宣言
   - `CdromTocStructures.cs`: TOC構造体定義

2. **.NET 10最新機能の活用**
   - `LibraryImport`属性（ソースジェネレーター）
   - Unsafe blocksの有効化
   - AOT対応の考慮

3. **Adapterパターンの徹底**
   - `ICdDrive`インターフェースによる抽象化
   - 将来的なライブラリ切り替えを容易にする

### セキュアリッピング実装計画
Phase 3で以下を自前実装：
- C2エラーポインタの解析
- セクター単位リトライロジック
- AccurateRip照合クライアント

---

## 影響範囲

### プロジェクト構造
```
Infrastructure/
├── Hardware/
│   ├── WindowsCdDriveAdapter.cs          # ICdDrive実装
│   ├── WindowsDriveDetectionService.cs
│   └── Native/
│       ├── NativeMethods.cs              # P/Invoke宣言
│       └── CdromTocStructures.cs         # TOC構造体
```

### 依存パッケージ
```xml
<PackageReference Include="System.Management" Version="10.0.0" />
```

> **追記（2026-12）**: System.Managementはその後どこからも使われなくなり、コミット`126cf91`で参照を削除した。現在のInfrastructureはこのパッケージに依存しない。本ADRの判断内容は記録としてそのまま残す。

### 非機能要件への影響
- ? **保守性**: 外部ライブラリ依存なしで長期保守可能
- ? **パフォーマンス**: ネイティブ直接呼び出しでオーバーヘッド最小
- ? **テスタビリティ**: Adapterパターンで完全モック可能
- ?? **実装工数**: セキュアリッピング機能の自作が必要（Phase 3で対応）

---

## 検証結果

### .NET 10互換性テスト
- ? `LibraryImport`属性の動作確認
- ? ソースジェネレーターによるコード生成確認
- ? ビルド成功（エラー0、警告0）

### パフォーマンステスト
- 未実施（Phase 3で実機テスト予定）

---

## 今後の見直しトリガー

以下の状況が発生した場合、技術選定を再検討する：

1. **CUETools.NETの公式NuGet復活**
   - バージョン2.2.4以降が公式リリースされた場合
   
2. **セキュアリッピング実装の技術的困難**
   - C2エラー処理が想定以上に複雑だった場合

3. **クロスプラットフォーム要件の追加**
   - macOS/Linux対応が必要になった場合（現要件では除外）

> **追記（2026-12-18）**: 読み取りオフセット補正とAccurateRip照合は[ADR 003](003-read-offset-and-accuraterip.md)で決定した。AccurateRipを自作する方針は維持するが、CUEToolsを採らない主な理由は、開発停止ではなくライセンス（GPL-2.0-or-later）とNuGetにないことに変わった。C2の扱いは別のADRで見直す。本ADRの判断内容は記録としてそのまま残す。

---

## 参考資料

- [Windows CD-ROM API Documentation (Microsoft)](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/_storage/)
- [LibraryImport Attribute (.NET 7+)](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/pinvoke-source-generation)
- [CD-DA Red Book Standard](https://en.wikipedia.org/wiki/Compact_Disc_Digital_Audio)

---

## 承認者

- **技術責任者**: AI Coding Agent (GitHub Copilot Workspace)
- **承認日**: 2025年1月（Phase 2 Step 2.1完了時）
- **レビュー状況**: ? 承認済み
