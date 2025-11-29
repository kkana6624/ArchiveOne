# Phase 4 コーデックライブラリ選定ドキュメント

## ?? 作成日
2025年1月

## ?? 目的
Phase 4以降で実装する各種コーデック（WAV/FLAC/MP3/AAC）のエンコーダーライブラリを選定する。

---

## ?? 要件定義

### 必須要件 (Must Have)
1. **.NET 10 対応**: .NET 10で動作すること
2. **NuGet提供**: 公式NuGetで入手可能であること
3. **長期保守性**: アクティブにメンテナンスされていること
4. **ライセンス**: 商用利用可能なライセンス
5. **ストリーミング対応**: チャンク単位での書き込みが可能

### 推奨要件 (Should Have)
1. **Pure .NET実装**: ネイティブDLL依存が少ない
2. **パフォーマンス**: 高速なエンコード処理
3. **詳細設定**: 圧縮レベル・ビットレートなどの細かい設定が可能

---

## ?? コーデック別ライブラリ調査

### 1. WAV (非圧縮PCM)

#### 選定: **標準ライブラリ (System.IO)**

**理由:**
- 外部依存なし
- WAVヘッダーは単純な構造（RIFF/WAVE）
- 手動実装で完全制御可能

**実装方針:**
```csharp
// Infrastructure/Encoders/WavEncoder.cs
public sealed class WavEncoder : IEncoder
{
    // WAVヘッダー生成（44 bytes）
    // PCMデータの直接書き込み
}
```

**ライブラリ:** なし (標準ライブラリのみ)

**実装タイミング:** ? Phase 4 Step 4.3

---

### 2. FLAC (可逆圧縮)

#### 選定候補の調査

**候補 1: FlacLibSharp**
- NuGet: `FlacLibSharp`
- GitHub: https://github.com/AaronLenoir/flaclibsharp
- ライセンス: LGPL
- .NET対応: ? .NET Standard 2.0 (互換性あり)
- 最終更新: 2020年 (?? 更新停止気味)

**候補 2: NAudio.Flac**
- NuGet: `NAudio.Flac` (NAudioの拡張)
- GitHub: https://github.com/naudio/NAudio
- ライセンス: MIT (? 商用利用可)
- .NET対応: ? .NET 6+ 対応
- 最終更新: 2024年 (? アクティブ)
- 特徴: NAudioエコシステムの一部

**候補 3: libFLAC (ネイティブラッパー)**
- P/Invoke経由でlibFLACを使用
- ライセンス: BSD (? 商用利用可)
- .NET対応: ラッパー実装が必要
- 特徴: 最も高速だが複雑

**推奨選定: NAudio.Flac**

**理由:**
- ? MITライセンス（商用利用可）
- ? アクティブにメンテナンス
- ? .NET 6+対応
- ? NAudioエコシステムの信頼性
- ? ストリーミングエンコード対応

**実装タイミング:** ?? Phase 4拡張 または Phase 7

---

### 3. MP3 (非可逆圧縮)

#### 選定候補の調査

**候補 1: NAudio (LAME経由)**
- NuGet: `NAudio.Lame`
- GitHub: https://github.com/Corey-M/NAudio.Lame
- ライセンス: MIT (? 商用利用可)
- .NET対応: ? .NET Standard 2.0
- 最終更新: 2023年 (? アクティブ)
- 特徴: LAMEエンコーダーのラッパー

**候補 2: lame.exe (外部プロセス)**
- ライセンス: LGPL
- .NET対応: Process経由で実行
- 特徴: 最も高品質だが依存が複雑

**推奨選定: NAudio.Lame**

**理由:**
- ? MITライセンス
- ? LAMEの高品質エンコード
- ? .NETネイティブ統合
- ? VBR/CBR/ABR対応
- ?? ネイティブDLL依存（lameenc.dll）

**実装タイミング:** ?? Phase 4拡張 または Phase 7

---

### 4. AAC (非可逆圧縮)

#### 選定候補の調査

**候補 1: NAudio + FFmpeg**
- NuGet: `NAudio` + `FFMpegCore`
- ライセンス: MIT (NAudio), LGPL (FFmpeg)
- .NET対応: ? .NET 6+
- 特徴: FFmpegを外部プロセスとして実行

**候補 2: Fraunhofer FDK AAC (ネイティブ)**
- ライセンス: 商用ライセンス必要 (??)
- .NET対応: ラッパー実装が必要
- 特徴: 最高品質

**推奨選定: NAudio + FFMpegCore**

**理由:**
- ? 追加ライセンス不要
- ? 高品質なAACエンコード
- ? .NET統合
- ?? FFmpeg.exeへの依存

**実装タイミング:** ?? Phase 7（優先度低）

---

## ?? 選定まとめ

| コーデック | ライブラリ | ライセンス | 実装フェーズ | 優先度 |
|-----------|-----------|-----------|-------------|--------|
| **WAV** | 標準ライブラリ | N/A | ? Phase 4.3 | **Must** |
| **FLAC** | NAudio.Flac | MIT | ?? Phase 4拡張/Phase 7 | **Should** |
| **MP3** | NAudio.Lame | MIT | ?? Phase 4拡張/Phase 7 | **Should** |
| **AAC** | FFMpegCore | MIT/LGPL | ?? Phase 7 | **Could** |

---

## ?? Phase 4 実装計画の修正

### Phase 4の範囲（確定）

**Step 4.1: パイプライン基盤設計** ? 完了
- インターフェース定義
- 進捗報告の型定義

**Step 4.2: System.Threading.Channels統合** ? 次のステップ
- RippingPipeline実装
- Producer-Consumerパターン

**Step 4.3: WAVエンコーダー実装** ? 今フェーズ
- WavEncoder実装 (標準ライブラリのみ)
- ストリーミング書き込み対応

**Step 4.4: 進捗報告の統合** ? 今フェーズ
- PipelineProgress統合
- 複数エンコーダー進捗集約

**Step 4.5-4.6: テスト** ? 今フェーズ
- 単体テスト
- 統合テスト（WAVのみ）

---

### Phase 4拡張（オプション）

Phase 4の基本実装完了後、以下を追加実装するか判断:

**Option A: Phase 4でFLAC/MP3も実装**
- 推定時間: +3-4日
- メリット: MVP時点でマルチコーデック対応完了
- デメリット: Phase 4が長期化

**Option B: Phase 7で追加コーデック実装**
- 推定時間: Phase 7で2-3日
- メリット: Phase 4を計画通りに完了
- デメリット: MVP時点ではWAVのみ

**推奨: Option B (Phase 7で追加)**

**理由:**
1. Phase 4の目標は「パイプライン基盤の確立」
2. WAVエンコーダーで設計検証が可能
3. 他のコーデックは同じインターフェースで追加可能
4. MVP(Phase 5)までの期間短縮

---

## ?? Phase 7: マルチコーデック拡張（新規フェーズ）

### 目標
WAVエンコーダーで確立したパイプライン設計に、FLAC/MP3エンコーダーを追加する。

### 実装内容

**Step 7.1: FlacEncoder実装** (1日)
```bash
dotnet add package NAudio.Flac
```
```csharp
// Infrastructure/Encoders/FlacEncoder.cs
public sealed class FlacEncoder : IEncoder
{
    // NAudio.Flacを使用したFLACエンコード
    // 圧縮レベル設定
}
```

**Step 7.2: Mp3Encoder実装** (1日)
```bash
dotnet add package NAudio.Lame
```
```csharp
// Infrastructure/Encoders/Mp3Encoder.cs
public sealed class Mp3Encoder : IEncoder
{
    // NAudio.Lameを使用したMP3エンコード
    // VBR/CBR設定
}
```

**Step 7.3: テストと検証** (1日)
- FLAC/MP3エンコーダーの単体テスト
- パイプラインでの並列エンコードテスト
- 実機での品質確認

**合計推定時間:** 3日

---

## ? アクションアイテム

### 今すぐ実施
- [x] ライブラリ選定完了
- [x] Phase 4範囲の明確化
- [x] Phase 7の新規計画作成

### Phase 4.3 実装時
- [ ] WavEncoder実装（標準ライブラリのみ）
- [ ] ストリーミングエンコードの実装
- [ ] WAVヘッダー生成ロジック

### Phase 4完了後に判断
- [ ] Phase 7実施判断（FLAC/MP3追加）
- [ ] または Phase 4拡張として実施

### Phase 7実施時
- [ ] NAudio.Flac パッケージ追加
- [ ] NAudio.Lame パッケージ追加
- [ ] FlacEncoder / Mp3Encoder 実装

---

## ?? フェーズ全体の依存関係

```
Phase 4 (パイプライン基盤 + WAV)
  ↓
Phase 5 (WinUI 3 統合)
  ↓
Phase 6 (メタデータ・UUID)
  ↓
Phase 7 (マルチコーデック拡張) ← 新規フェーズ
  ↓
Phase 8 (AccurateRip統合)
```

---

## ?? 結論

### Phase 4での実装範囲
? **WAVエンコーダーのみ実装**
- 外部依存なし
- パイプライン設計の検証に最適
- MVP達成に必要十分

### Phase 7での拡張
?? **FLAC/MP3エンコーダー追加**
- NAudio.Flac / NAudio.Lame を使用
- Phase 4の設計を活用
- インターフェース実装のみで追加可能

---

**ライブラリ選定完了。Phase 4.2の実装に進む準備ができました。**
