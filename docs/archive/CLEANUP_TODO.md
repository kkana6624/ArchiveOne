> **アーカイブ**: この文書は過去の記録で、今後は更新しない。記載の削除・整理作業はすべて完了済み。現在の状況は[STATUS.md](../STATUS.md)を参照すること。

# 不要ファイル・要整理ファイル一覧

**作成日:** 2025年1月  
**目的:** プロジェクトクリーンアップのための削除/整理候補ファイルリスト

---

## ? 削除推奨ファイル

### 1. テンプレート生成の空ファイル

```
?? ArchiveOne.Infrastructure/
  ├── ? Class1.cs                    # 空のテンプレートクラス、実装なし
```

**理由:** プロジェクト作成時の自動生成ファイルで、実装が存在しない。

**対応:** 削除

---

## ?? 整理推奨ファイル（アーカイブ推奨）

### 2. Phase別の詳細ドキュメント

```
?? docs/
  ├── ?? phase3/                       # Phase 3（セキュアリッピング）関連
  │   ├── ?? PHASE3_KICKOFF.md
  │   ├── ?? SECURE_RIPPING_IMPLEMENTATION_PLAN.md
  │   ├── ?? STEP3.1_COMPLETION_REPORT.md
  │   ├── ?? STEP3.2_COMPLETION_REPORT.md
  │   ├── ?? STEP3.3_COMPLETION_REPORT.md
  │   ├── ?? STEPS_SUMMARY.md
  │   └── ?? TECHNICAL_DISCOVERIES_SUMMARY.md
  │
  ├── ?? phase4/                       # Phase 4（パイプライン）関連
  │   ├── ?? CODEC_LIBRARY_SELECTION.md
  │   ├── ?? CONSOLE_APP_RELEASE_REPORT.md
  │   ├── ?? PHASE4_COMPLETION_REPORT.md
  │   ├── ?? PHASE4_IMPLEMENTATION_PLAN_REVISED.md
  │   ├── ?? STEP4.1_COMPLETION_REPORT.md
  │   ├── ?? STEP4.2_COMPLETION_REPORT.md
  │   ├── ?? STEP4.3_COMPLETION_REPORT.md
  │   ├── ?? STEP4.6_COMPLETION_REPORT.md
  │   └── ?? TEST_CLEANUP_REPORT.md
  │
  ├── ?? phase5/                       # Phase 5（WinUI 3）関連
  │   ├── ?? PHASE4_TO_PHASE5_TRANSITION.md
  │   ├── ?? PHASE5_IMPLEMENTATION_PLAN.md
  │   ├── ?? QUICKSTART.md             # 文字化け・情報古い
  │   ├── ?? STEP5.1_COMPLETION_REPORT.md
  │   ├── ?? STEP5.2_COMPLETION_REPORT.md
  │   └── ?? STEP5.3_IMPLEMENTATION_PLAN.md  # 文字化け
  │
  └── ?? phase7/                       # Phase 7（将来）関連
      ├── ?? INTEGRATION_TEST_PLAN.md
      └── ?? PHASE7_IMPLEMENTATION_PLAN.md
```

**理由:** 
- 開発プロセスの詳細記録だが、現在は参照頻度が低い
- 一部のファイルで文字化けが発生している
- Phase完了後は歴史的記録としての価値のみ

**推奨対応:**
1. **オプションA（推奨）:** `docs/archive/` ディレクトリを作成し、全て移動
2. **オプションB:** 削除（Gitヒストリーに残るため実質的な損失なし）
3. **オプションC:** ZIPアーカイブにまとめて `docs/phase_archives.zip` として保存

---

## ?? 統合・リネーム推奨ファイル

### 3. encodersディレクトリのドキュメント

```
?? encoders/
  ├── ?? README.md                    # エンコーダーバイナリの説明
  └── ?? VERSION.md                   # バージョン情報
```

**理由:** 
- `encoders/README.md` の内容は `docs/PROJECT_STATUS.md` に統合可能
- `VERSION.md` は `encoders/README.md` に統合するか、別途 `docs/ENCODERS.md` として整理

**推奨対応:**
1. `docs/ENCODERS.md` を新規作成し、エンコーダー関連情報を集約
2. `encoders/README.md` は簡潔な説明のみに変更
3. `encoders/VERSION.md` は削除し、情報を `docs/ENCODERS.md` へ移行

---

### 4. publishディレクトリ

```
?? publish/
  └── ?? ConsoleApp/
      ├── ?? README.md
      └── ?? VERSION.md
```

**理由:** 
- ConsoleAppはPoC・デバッグ目的で、現在はPresentationがメイン
- publishディレクトリ自体がビルド成果物置き場として明確でない

**推奨対応:**
1. **オプションA:** `publish/` ディレクトリ全体を削除（ビルド成果物は `.gitignore` で除外）
2. **オプションB:** `publish/` を `releases/` にリネームし、正式リリース用に整備

---

## ? 保持推奨ファイル（現状維持）

### ルートレベルのコアドキュメント
```
?? docs/
  ├── ? REQUIREMENTS.md              # 要件定義（更新済み）
  ├── ? ARCHITECTURE.md              # アーキテクチャ設計
  ├── ? PLAN.md                      # 実装計画（更新済み）
  └── ? PROJECT_STATUS.md            # プロジェクト状況（新規作成）
```

**理由:** プロジェクトの根幹情報として常に参照される

---

## ??? 自動生成ファイル（Git管理外推奨）

以下のファイルは `.gitignore` で除外すべき（既に除外されているはず）：

```
obj/                              # ビルド中間ファイル
bin/                              # ビルド出力
*.user                            # Visual Studio個人設定
.vs/                              # Visual Studio設定
```

---

## ?? クリーンアップアクションプラン

### ステップ1: 即座に削除可能
```bash
# 空のテンプレートファイル削除
rm ArchiveOne.Infrastructure/Class1.cs
```

### ステップ2: Phase別ドキュメントのアーカイブ
```bash
# アーカイブディレクトリ作成
mkdir -p docs/archive

# Phase別ドキュメント移動
mv docs/phase3 docs/archive/
mv docs/phase4 docs/archive/
mv docs/phase5 docs/archive/
mv docs/phase7 docs/archive/
```

### ステップ3: エンコーダー情報の統合
```bash
# 新規ドキュメント作成
# docs/ENCODERS.md を作成し、encoders/README.md と VERSION.md の内容を統合
```

### ステップ4: publishディレクトリ整理
```bash
# オプションA: 削除
rm -rf publish/

# オプションB: リネーム
mv publish releases
```

---

## ?? 注意事項

1. **削除前にGitコミット:** 削除作業は必ず独立したコミットとして記録
2. **バックアップ確認:** ローカルとリモートの両方でヒストリーが保持されていることを確認
3. **段階的実施:** 全削除を一度に行わず、カテゴリー毎に実施

---

## ?? 削除後の期待される効果

- **リポジトリサイズ削減:** 約10-15%（古いドキュメント削除）
- **可読性向上:** ルートレベルのドキュメント構造がシンプルに
- **メンテナンス性向上:** 更新すべきドキュメントが明確に

---

## 最終判断

| ファイル/ディレクトリ | アクション | 優先度 |
|-------------------|----------|--------|
| `Class1.cs` | ? 削除 | ?? 高 |
| `docs/phase3/` | ?? アーカイブ | ?? 中 |
| `docs/phase4/` | ?? アーカイブ | ?? 中 |
| `docs/phase5/` | ?? アーカイブ | ?? 中 |
| `docs/phase7/` | ?? アーカイブ | ?? 低 |
| `encoders/README.md` | ?? 統合 | ?? 中 |
| `encoders/VERSION.md` | ?? 統合 | ?? 中 |
| `publish/` | ? 削除 or ?? リネーム | ?? 低 |

---

**作成者による推奨アクション順序:**

1. ? `Class1.cs` 削除（即実施可能）
2. ? `docs/archive/` 作成とPhase別ドキュメント移動
3. ? `docs/ENCODERS.md` 作成（Phase 6開始前に）
4. ? `publish/` 整理（Phase 7で正式リリース準備時に）

---

**次のステップ:** 上記リストを確認し、削除/移動を実施してください。
