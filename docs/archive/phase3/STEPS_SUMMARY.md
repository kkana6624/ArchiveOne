# Phase 3: ステップサマリー

## 概要
セキュアリッピング機能を5つのステップに分割して実装します。

---

## ステップ一覧

### ? Phase 2完了（前提条件）
- [x] TOC読み取り機能
- [x] P/Invoke基盤
- [x] SafeHandle実装
- [x] 実機動作確認

---

### ? Step 3.1: 音声データ読み取り（完了）

**実装時間**: 2時間（予定3時間より1時間短縮）

**成果物**:
- ? `RAW_READ_INFO` 構造体（16 bytes）
- ? `IOCTL_CDROM_RAW_READ` 定義（0x0002403E）
- ? `ReadSectorsAsync()` メソッド
- ? 単体テスト（RawReadInfoTests.cs）
- ? 統合テスト（Step31IntegrationTests.cs）
- ? InternalsVisibleTo設定

**実機テスト結果**:
- ? 1セクター（2,352 bytes）読み取り成功
- ? 10セクター（23,520 bytes）読み取り成功
- ?? 128セクター（301,056 bytes）失敗（Win32エラー87）

**技術的発見**:
1. **TrackModeパラメータ**: `byte 0x01` → `uint 0x02`に変更で正常動作
2. **128セクター制限**: ドライバの転送サイズ制限（64-128KB）
3. **最適バルクサイズ**: 26セクター（EAC準拠）が推奨

**完了条件達成**:
- [x] 実機で1セクター読み取り成功
- [x] 実機で10セクター読み取り成功
- [x] 既存テスト全成功（リグレッションなし）

**依存関係**: Phase 2 ?

**詳細**: `docs/phase3/STEP3.1_COMPLETION_REPORT.md`

---

### ?? Step 3.2: C2エラー検知（計画更新）

**実装時間**: 2時間（予定5時間から短縮）

**目標**: C2サポート確認機能の実装（完全なC2実装は将来拡張）

**成果物**:
- `SectorReadResult` 型
- `C2ErrorInfo` 型
- `SupportsC2Async()` メソッド（保守的実装）
- ICdDriveインターフェース拡張
- 単体テスト

**実装方針の変更**:
- ? 完全なC2エラー検知実装（複雑性が高い）
- ? `SupportsC2Async`の基本実装（常にfalseを返す）
- ? Step 3.3で多数決方式を使用する基盤整備

**完了条件**:
- [ ] SectorReadResult型が定義されている
- [ ] C2ErrorInfo型が定義されている
- [ ] SupportsC2Asyncが実装されている
- [ ] ICdDriveインターフェースに追加されている
- [ ] 単体テストが作成されている

**依存関係**: Step 3.1 ?

**注記**: C2の完全実装は将来の拡張として残す

---

### ?? Step 3.3: セクター再読み込み（計画更新）

**実装時間**: 3時間（予定4時間から短縮）

**目標**: エラーセクターの自動再読み込み + バルクサイズ最適化

**成果物**:
- `ISecureRipperService` インターフェース
- `SecureRipperService` 実装
- `RippingProgress` 型
- フォールバックロジック（26→10セクター）
- 進捗報告機能
- 単体テスト

**設計変更（Step 3.1の発見を反映）**:
- ? `BulkSectorCount = 26`（変更前: 128）
- ? フォールバックロジック追加
- ? C2非対応を前提とした多数決方式

**実装内容**:
```csharp
private const int BulkSectorCount = 26; // EAC準拠
private const int FallbackSectorCount = 10;

// 26セクター失敗時は10セクターにフォールバック
if (ERROR_INVALID_PARAMETER && count > FallbackSectorCount)
{
    // 小さいチャンクで分割読み取り
}
```

**完了条件**:
- [ ] ISecureRipperServiceが定義されている
- [ ] SecureRipperServiceが実装されている
- [ ] バルクサイズ26セクターで動作する
- [ ] フォールバックロジック（26→10）が動作する
- [ ] 進捗報告が実装されている
- [ ] 単体テストが作成されている
- [ ] 実機でトラック全体を読み取り可能

**依存関係**: Step 3.2

**参考**: `docs/phase3/128_SECTOR_LIMITATION_ANALYSIS.md`

---

### ?? Step 3.4: AccurateRip照合（変更なし）

**実装時間**: 4時間（予定通り）

**目標**: 読み取り精度をAccurateRip DBで検証

**成果物**:
- `AccurateRipResult` 型
- `AccurateRipDiscId` 型
- `IAccurateRipService` インターフェース
- `AccurateRipService` 実装
- DiscID計算
- チェックサム計算
- HTTP通信
- 単体テスト

**完了条件**:
- [ ] AccurateRip関連型が定義されている
- [ ] IAccurateRipServiceが定義されている
- [ ] AccurateRipServiceが実装されている
- [ ] DiscID計算が実装されている
- [ ] チェックサム計算が実装されている
- [ ] HTTP通信が実装されている
- [ ] 単体テストが作成されている

**依存関係**: Step 3.1（Step 3.3と並行可能）

---

### ?? Step 3.5: オフセット補正（変更なし）

**実装時間**: 2時間（予定通り）

**目標**: ドライブ固有のオフセットを補正

**成果物**:
- `IDriveOffsetService` インターフェース
- `DriveOffsetService` 実装
- 既知オフセットDB
- `ApplyOffset()` メソッド
- 単体テスト

**完了条件**:
- [ ] IDriveOffsetServiceが定義されている
- [ ] DriveOffsetServiceが実装されている
- [ ] 既知のオフセットDBが組み込まれている
- [ ] ApplyOffsetが正常動作する
- [ ] 単体テストが作成されている

**依存関係**: Step 3.1（Step 3.3, 3.4と並行可能）

---

## 実装順序

### 推奨順序（直列）
```
Step 3.1 ? → Step 3.2 → Step 3.3 → Step 3.4 → Step 3.5
```

**理由**:
- Step 3.1, 3.2, 3.3は強い依存関係
- Step 3.4, 3.5は独立して実装可能

### 最速順序（並行）
```
Step 3.1 ? → Step 3.2 → Step 3.3
                      ?
                       Step 3.4 → Step 3.5
```

**メリット**: 総実装時間を短縮
**デメリット**: 統合時の調整が必要

---

## 実装工数（更新版）

| Step | タスク | 最小 | 最大 | 予定 | 実績 | 状態 |
|------|--------|------|------|------|------|------|
| 3.1 | 音声読み取り | 2h | 4h | 3h | 2h | ? 完了 |
| 3.2 | C2サポート確認 | 1.5h | 3h | 2h | - | ?? 計画更新 |
| 3.3 | リトライ + フォールバック | 2.5h | 4h | 3h | - | ?? 計画更新 |
| 3.4 | AccurateRip | 3h | 5h | 4h | - | 変更なし |
| 3.5 | オフセット | 1.5h | 2.5h | 2h | - | 変更なし |
| **合計** | | **10.5h** | **18.5h** | **14h** | **2h** | **14%完了** |

**バッファ**: +20% = 16.8時間  
**実作業日数**: 2日

**進捗**: 
- ? Step 3.1完了（予定より1時間短縮）
- ?? 合計14時間（予定18時間から4時間短縮）

---

## マイルストーン

### ? Milestone 1: 基本読み取り（Step 3.1完了）
- ? 音声データの基本読み取りが動作
- ? Phase 4への最小限の準備完了
- ? バルクサイズ制限の特定
- ? 最適化方針の確立

**達成日**: 2025年1月

### ?? Milestone 2: セキュア読み取り（Step 3.3完了目標）
- セキュアリッピング機能の実装
- バルクサイズ最適化（26セクター + フォールバック）
- 実機でのトラック全体読み取り

**目標日**: Step 3.2, 3.3完了後

### ?? Milestone 3: 品質保証（Step 3.4, 3.5完了目標）
- AccurateRip照合で正確性保証
- オフセット補正で完全性保証
- **Phase 3完全完了**

**目標日**: 全ステップ完了後

---

## Phase 3完了判定（更新版）

### Must（必須条件）
- [x] **Step 3.1完了**: 音声データ読み取り動作
- [ ] Step 3.2完了: C2サポート確認機能
- [ ] Step 3.3完了: セキュアリッピング動作
- [ ] 実機でトラック全体を読み取り成功
- [ ] 全単体テストが成功
- [ ] バルクサイズ最適化の動作確認

### Should（推奨条件）
- [ ] Step 3.4完了: AccurateRip照合
- [ ] Step 3.5完了: オフセット補正
- [ ] 実機での読み取り速度測定
- [ ] バルクサイズ最適化の検証

### Nice to Have（オプション）
- [ ] 完全なC2エラー検知実装
- [ ] 複数のCDでテスト
- [ ] 傷のあるCDでエラー処理確認
- [ ] パフォーマンス最適化

---

## 技術的発見のまとめ

### Step 3.1で判明した制約

#### 1. TrackModeパラメータの型
```
? byte TrackMode = 0x01 → Win32エラー1
? uint TrackMode = 0x02 → 正常動作
```

#### 2. バルクサイズ制限
```
制限原因: Windows CD-ROMドライバの転送サイズ制限（64-128KB）

セクター数 | データサイズ | 結果
----------|------------|------
1-10      | 2-23 KB    | ? 成功
26        | 60 KB      | ? 推奨（EAC準拠）
64        | 147 KB     | ?? 環境依存
128       | 294 KB     | ? 失敗
```

**対応方針:**
- BulkSectorCountを26に設定
- フォールバックロジック（26→10→1）実装

#### 3. バッファ管理パターン
```csharp
IntPtr bufferPtr = Marshal.AllocHGlobal(buffer.Length);
try
{
    // DeviceIoControl
    Marshal.Copy(bufferPtr, buffer, 0, bytesReturned);
}
finally
{
    Marshal.FreeHGlobal(bufferPtr);
}
```

---

## リスク管理（更新版）

### ? リスク1: バルクサイズ制限（解決済み）
**影響**: 128セクター一括読み取りが不可  
**対策**: 26セクター + フォールバック  
**ステータス**: ? **解決済み**

### ?? リスク2: C2実装の複雑性
**影響**: C2完全実装が困難  
**対策**: 保守的実装 + 多数決方式  
**ステータス**: ?? **対策計画済み**

### ?? リスク3: AccurateRip接続失敗
**影響**: 正確性検証不可  
**対策**: オフライン動作モード  
**ステータス**: ?? **計画中**

### ? リスク4: 工数超過
**影響**: 予定遅延  
**対策**: Step 3.1で1時間短縮済み  
**ステータス**: ? **管理下**

---

## 次のアクション

### 即座に開始
?? **Step 3.2の実装を開始**

**手順**:
1. Task 3.2.1: C2関連構造体の定義
2. Task 3.2.2: SupportsC2Asyncの実装（保守的）
3. Task 3.2.3: ICdDriveインターフェース拡張
4. Task 3.2.4: テスト作成

**準備完了**: ??

---

## 参考資料

### 完了レポート
- ? `docs/phase3/STEP3.1_COMPLETION_REPORT.md`
- ? `docs/phase3/128_SECTOR_LIMITATION_ANALYSIS.md`
- ? `docs/phase2/PHASE2_COMPLETION_REPORT.md`

### 技術仕様
- EAC（Exact Audio Copy）: バルクサイズ26セクター
- AccurateRip: http://www.accuraterip.com/3rdparty-access.htm
- Windows CD-ROM API: IOCTL_CDROM_RAW_READ

---

**Phase 3実装: Step 3.1完了、Step 3.2開始準備完了** ?
