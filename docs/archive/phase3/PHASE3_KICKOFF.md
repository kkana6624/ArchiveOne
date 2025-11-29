# Phase 3 キックオフ: セキュアリッピング機能

## ?? Phase 3の目標

**EAC（Exact Audio Copy）相当の高精度リッピングを実現する**

### 主要機能
1. ? **音声データ読み取り**: Bit-perfect品質
2. ? **C2エラー検知**: ハードウェアレベルのエラー検出
3. ? **自動リトライ**: エラーセクターの再読み込み
4. ? **AccurateRip照合**: 世界標準との一致確認
5. ? **オフセット補正**: ドライブ固有のズレ補正

---

## ?? Phase 2の成果（基盤）

### ? 確立された技術
| 技術 | 状態 | 品質 |
|------|------|------|
| **P/Invoke実装** | 完了 | 実機検証済み ? |
| **TOC読み取り** | 完了 | 7トラック成功 ? |
| **SafeHandle** | 完了 | メモリリークなし ? |
| **Result型** | 完了 | 型安全確保 ? |
| **Clean Architecture** | 完了 | 完全準拠 ? |

### ? 実機テスト結果
```
ドライブ: E: (CD-ROM)
ディスク: Audio CD (7トラック)
TOC読み取り: 成功（63ms）
トラック時間: 41:02
総フレーム数: 184,850
```

**Phase 3への準備**: ?? **完璧**

---

## ??? Phase 3ロードマップ

### Step 3.1: 音声データ読み取り（3時間）
```
[Phase 2基盤] → [RAW_READ_INFO] → [ReadSectorsAsync] → [実機テスト]
```
**成果物**: 音声データの基本読み取り機能

### Step 3.2: C2エラー検知（5時間）
```
[Step 3.1] → [C2構造体] → [ReadSectorsWithC2Async] → [ParseC2Errors]
```
**成果物**: ハードウェアエラー検出機能

### Step 3.3: セクター再読み込み（4時間）
```
[Step 3.2] → [SecureRipperService] → [リトライロジック] → [進捗報告]
```
**成果物**: EAC相当のセキュアリッピング

### Step 3.4: AccurateRip照合（4時間）
```
[Step 3.1] → [AccurateRipService] → [DiscID計算] → [HTTP照合]
```
**成果物**: 読み取り精度の検証機能

### Step 3.5: オフセット補正（2時間）
```
[Step 3.1] → [DriveOffsetService] → [オフセットDB] → [ApplyOffset]
```
**成果物**: ドライブ固有の補正機能

---

## ?? 実装スケジュール

### タイムライン
```
Day 1 (8h):
  09:00-12:00 → Step 3.1 (3h)
  13:00-18:00 → Step 3.2 (5h)

Day 2 (8h):
  09:00-13:00 → Step 3.3 (4h)
  14:00-18:00 → Step 3.4 (4h)

Day 3 (2h):
  09:00-11:00 → Step 3.5 (2h)
  11:00-12:00 → 統合テスト・ドキュメント
```

**総実装時間**: 18時間（2.5日）

---

## ?? 完了基準

### Must（必須）
- [ ] **Step 3.1-3.3完了**: セキュアリッピング動作
- [ ] **実機検証**: トラック全体の読み取り成功
- [ ] **C2対応確認**: エラー検知動作
- [ ] **単体テスト**: 全テスト成功

### Should（推奨）
- [ ] **Step 3.4完了**: AccurateRip照合
- [ ] **Step 3.5完了**: オフセット補正
- [ ] **EAC比較**: Bit-perfect一致

### Nice to Have（オプション）
- [ ] 複数CD検証
- [ ] 傷CD処理確認
- [ ] パフォーマンス最適化

---

## ??? 開発環境

### 必要なツール
- ? Visual Studio 2025 / .NET 10
- ? 物理CD-ROMドライブ（E:）
- ? 音声CD（複数枚推奨）
- ? xUnit / FluentAssertions

### 推奨環境
- ? C2対応ドライブ（Pioneer, Plextor等）
- ? AccurateRipに登録されているCD
- ? EAC（比較用）

---

## ?? 技術参考資料

### Windows CD-ROM API
- IOCTL_CDROM_READ_CD: 音声データ読み取り
- C2エラーポインタ: 296バイト/セクター
- セクターサイズ: 2352バイト（CD-DA）

### AccurateRip
- URL: http://www.accuraterip.com/
- DiscID計算: TOCベース
- Checksum: CRC32変種

### ドライブオフセット
- サンプル単位: 1サンプル = 4バイト（16bit stereo）
- 主要ドライブ: Pioneer +48, Plextor +30

---

## ?? 開発フロー

### 各ステップの流れ
```
1. タスク分析 (10分)
   ↓
2. テスト作成 (20-30%)
   ↓
3. 実装 (50-60%)
   ↓
4. 単体テスト実行 (10%)
   ↓
5. 実機テスト (10%)
   ↓
6. ドキュメント更新 (5%)
```

### コミット戦略
- 各タスク完了時にコミット
- テスト成功を確認してからコミット
- コミットメッセージは明確に

---

## ?? リスク管理

### 既知のリスク

#### リスク1: C2非対応ドライブ
**確率**: 中  
**影響**: 中  
**対策**: 多数決方式のフォールバック実装済み

#### リスク2: IOCTL_CDROM_READ_CDの動作不良
**確率**: 低  
**影響**: 高  
**対策**: Phase 2でP/Invoke実装の信頼性確認済み

#### リスク3: AccurateRip接続失敗
**確率**: 低  
**影響**: 低  
**対策**: オフライン動作モード実装

#### リスク4: 実装工数超過
**確率**: 中  
**影響**: 中  
**対策**: Step 3.4, 3.5を後回し可能

---

## ?? チェックリスト

### Phase 3開始前
- [x] Phase 2完了確認
- [x] 実機テスト環境整備
- [x] Phase 3計画レビュー
- [x] 技術資料収集

### Step 3.1開始前
- [ ] RAW_READ_INFO仕様確認
- [ ] IOCTL_CDROM_READ_CD仕様確認
- [ ] テストケース設計
- [ ] Phase 2コードレビュー

---

## ?? 次のアクション

### 即座に開始すべきタスク

#### Task 3.1.1: RAW_READ_INFO構造体定義（30分）
**ファイル**: `ArchiveOne.Infrastructure/Hardware/Native/CdromTocStructures.cs`

**実装内容**:
```csharp
[StructLayout(LayoutKind.Sequential)]
internal struct RAW_READ_INFO
{
    public long DiskOffset;
    public uint SectorCount;
    public byte TrackMode;
}
```

**テスト内容**:
```csharp
[Fact]
public void RAW_READ_INFO_ShouldHaveCorrectSize()
{
    int size = Marshal.SizeOf<RAW_READ_INFO>();
    size.Should().Be(16); // 8 + 4 + 1 + padding
}
```

---

## ?? サポート

### 技術的な問題
- Phase 2の実装を参照
- P/Invokeパターンを踏襲
- SafeHandleを使用

### 実機テストの問題
- ドライブが認識されない → Phase 2のテストを再実行
- ディスクが読めない → 別のCDで試す
- C2が動作しない → 多数決方式にフォールバック

---

## ?? Phase 3開始宣言

**準備状況**: ?? **完璧**

**次のステップ**: Step 3.1（音声データ読み取り）の実装開始

**予定時間**: 3時間

**開始日時**: 準備完了次第

---

**Phase 3: セキュアリッピング機能の実装を開始します！**

Step 3.1から実装を開始しますか？
