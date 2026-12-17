> **アーカイブ**: この文書は過去の記録で、今後は更新しない。Phase 5時点の記録で、その後削除された型・テストへの参照を含む。現在の状況は[STATUS.md](../STATUS.md)を参照すること。

# ArchiveOne テスト戦略サマリー

## ?? 概要

このドキュメントは、ArchiveOneプロジェクト全体のテスト戦略をまとめたものです。

---

## ?? テスト階層

```
┌─────────────────────────────────────────┐
│         テストピラミッド                  │
└─────────────────────────────────────────┘

           ┌───────────┐
           │ 実機テスト  │  1個 (コンソールアプリ)
           │  (E2E)     │
           └───────────┘
                 │
           ┌───────────┐
           │ 統合テスト  │  Phase 7で10-15個追加予定
           │           │  (Phase 4では削除)
           └───────────┘
                 │
        ┌────────────────┐
        │   単体テスト     │  105個 (Phase 4完了時点)
        │                 │
        └────────────────┘
```

---

## ?? Phase別テスト統計

| Phase | 単体テスト | 統合テスト | 実機テスト | 合計 |
|-------|-----------|-----------|-----------|------|
| Phase 0 | 0 | 0 | 0 | 0 |
| Phase 1 | 23 | 0 | 0 | 23 |
| Phase 2 | 27 | 0 | 1* | 28 |
| Phase 3 | 28 | 0 | 1* | 29 |
| Phase 4 | 27 | 0** | 1 | 28 |
| **合計** | **105** | **0** | **1*** | **106** |

\* Manual Integration Testsとして実装（実機必須）  
\*\* Phase 7で実装予定

---

## ? Phase 4 テスト状況

### 単体テスト: 105テスト成功

#### Domain層 (31テスト)
- **Phase 1-3**: 23テスト
  - `DiscTests.cs`: 9テスト
  - `TrackTests.cs`: 7テスト
  - `ResultTests.cs`: 7テスト

- **Phase 4**: 8テスト
  - `AudioFormatTests.cs`: 3テスト
  - `EncodingProgressTests.cs`: 3テスト
  - `PipelineProgressTests.cs`: 2テスト

#### Application層 (32テスト)
- **Phase 1-3**: 24テスト
  - `LoadDiscUseCaseTests.cs`: 5テスト
  - `SecureRipperServiceTests.cs`: 19テスト

- **Phase 4**: 8テスト
  - `RippingPipelineTests.cs`: 8テスト

#### Infrastructure層 (42テスト)
- **Phase 2-3**: 31テスト
  - `WindowsDriveDetectionServiceTests.cs`: 4テスト
  - `WindowsCdDriveAdapterTests.cs`: 8テスト
  - `TocHelperTests.cs`: 7テスト
  - その他

- **Phase 4**: 11テスト
  - `WavEncoderTests.cs`: 11テスト

### 統合テスト: Phase 7で実装予定

**削除理由（Phase 4）:**
1. 非現実的なシナリオ（同じエンコーダー型の複数インスタンス）
2. モックの複雑性が高すぎる
3. 実機テストで十分な検証が可能

**Phase 7での実装計画:**
- ? 現実的なシナリオのみ
- ? 異なるエンコーダー型の組み合わせ（WAV + FLAC + MP3）
- ? 実際のエンコーダーを使用
- ? 10-15個の統合テスト

詳細: `docs/phase7/INTEGRATION_TEST_PLAN.md`

### 実機テスト: 1テスト（コンソールアプリ）

**ArchiveOne.ConsoleApp**
- ? CDドライブ検出
- ? ディスク読み取り
- ? TOC解析
- ? トラック選択
- ? リッピング
- ? WAVエンコード
- ? 進捗表示
- ? エラーハンドリング

実行方法:
```sh
dotnet run --project ArchiveOne.ConsoleApp
```

---

## ?? テストカバレッジ

### Phase 4完了時点

| 層 | カバレッジ | 備考 |
|---|-----------|------|
| Domain | ~100% | 全ドメインロジックをテスト |
| Application | ~95% | 主要ユースケースをカバー |
| Infrastructure | ~85% | Windows APIは実機テストで検証 |

### Phase 7目標

| 層 | カバレッジ | 備考 |
|---|-----------|------|
| Domain | ~100% | 維持 |
| Application | ~95% | 維持 |
| Infrastructure | ~90% | FLAC/MP3エンコーダー追加 |
| **統合** | **新規** | **10-15テスト追加** |

---

## ?? テストガイドライン

### 単体テストの原則

1. **Fast**: 高速に実行できる
2. **Independent**: 他のテストに依存しない
3. **Repeatable**: 何度実行しても同じ結果
4. **Self-Validating**: 自動で成否を判定
5. **Timely**: 実装と同時に作成

### モックの使用

```csharp
// ? Good: 境界でモック
var mockDrive = Substitute.For<ICdDrive>();
var service = new SecureRipperService(mockDrive, logger);

// ? Bad: 内部実装をモック
var mockService = Substitute.For<ISecureRipperService>();
```

### 統合テストの原則（Phase 7）

1. **Realistic**: 実際の使用ケースをテスト
2. **End-to-End**: 複数コンポーネントの統合
3. **Real Components**: 可能な限り実際のコンポーネントを使用
4. **Minimal Mocks**: モックは最小限に

---

## ?? テスト実行

### すべてのテスト
```sh
dotnet test
```

### 特定のテストクラス
```sh
dotnet test --filter "FullyQualifiedName~RippingPipelineTests"
```

### 特定のフェーズ
```sh
# Phase 4のテストのみ
dotnet test --filter "FullyQualifiedName~PipelineProgress|EncodingProgress|AudioFormat|RippingPipeline|WavEncoder"
```

### 実機テスト
```sh
dotnet run --project ArchiveOne.ConsoleApp
```

---

## ?? Phase 7 TODO

### 統合テスト実装
- [ ] テストデータ生成ユーティリティ
- [ ] WAV + FLAC 統合テスト
- [ ] WAV + FLAC + MP3 統合テスト
- [ ] エンコーダー設定テスト（圧縮レベル、ビットレート）
- [ ] パフォーマンステスト
- [ ] エラーハンドリングテスト

### ドキュメント更新
- [ ] 統合テスト実装レポート
- [ ] テストカバレッジレポート
- [ ] CI/CD統合

---

## ?? まとめ

**Phase 4の成果:**
- ? 105単体テスト全成功
- ? 実機テスト成功
- ? Clean Architecture準拠
- ? 高いテストカバレッジ

**Phase 7の目標:**
- ?? 10-15統合テスト追加
- ?? マルチエンコーダー検証
- ?? パフォーマンス検証

**テスト駆動開発（TDD）の継続** ??
