# ArchiveOne Encoder Versions

## 現在のバージョン

| エンコーダー | バージョン | リリース日 | ステータス |
|------------|-----------|-----------|-----------|
| **FLAC** | 1.5.0 | 2024-11-29 | ? 最新 |
| **LAME** | 3.100.1 | 2020-04-09 | ? 安定版 |

---

## FLAC 1.5.0

### 配置済み
- **配置場所**: `encoders\flac.exe`
- **ファイルサイズ**: 339,456 bytes (331 KB)
- **アーキテクチャ**: Windows 64-bit

### ダウンロード元
- **公式サイト**: https://xiph.org/flac/download.html
- **Windows 64-bit**: https://ftp.osuosl.org/pub/xiph/releases/flac/flac-1.5.0-win.zip

### 変更履歴
- FLAC 1.5.0 (2024-11-29)
  - Latest stable release
  - Performance improvements
  - Updated dependencies
- FLAC 1.4.3 (2023-10-23)
  - Bug fixes and performance improvements
  - Updated dependencies
- FLAC 1.4.2 (2023-01-01)
  - Security fixes
  - Improved compression

### ハッシュ値 (SHA256)
```powershell
# 確認方法
Get-FileHash .\encoders\flac.exe -Algorithm SHA256
```

---

## LAME 3.100.1

### 配置済み
- **配置場所**: `encoders\lame.exe`
- **ファイルサイズ**: 1,760,256 bytes (1.68 MB)
- **アーキテクチャ**: Windows 64-bit

### ダウンロード元
- **公式サイト**: https://lame.sourceforge.io/
- **Rarewares**: https://www.rarewares.org/mp3-lame-bundle.php
- **ビルド情報**: Intel optimized build (2020-04-09)

### 変更履歴
- LAME 3.100.1 (2020-04-09)
  - Optimized build for Intel processors
  - Based on official LAME 3.100
- LAME 3.100 (2017-10-13)
  - Final release of LAME 3.x series
  - Improved VBR quality
  - Bug fixes

### ハッシュ値 (SHA256)
```powershell
# 確認方法
Get-FileHash .\encoders\lame.exe -Algorithm SHA256
```

---

## バージョン確認方法

### PowerShell
```powershell
# FLACバージョン確認
.\encoders\flac.exe --version

# LAMEバージョン確認
.\encoders\lame.exe --version
```

### 期待される出力

#### FLAC 1.5.0
```
flac 1.5.0
Copyright (C) 2000-2009  Josh Coalson, 2011-2024  Xiph.Org Foundation
flac comes with ABSOLUTELY NO WARRANTY.  This is free software, and you are
welcome to redistribute it under certain conditions.  Type `flac' for details.
```

#### LAME 3.100.1
```
LAME 64bits version 3.100.1 (http://lame.sf.net)
```

---

## 更新履歴

| 日付 | 変更内容 |
|------|---------|
| 2025-01-20 | FLAC 1.5.0とLAME 3.100.1を配置完了 |
| 2025-01-20 | Phase 7.1: FLAC 1.4.3を推奨バージョンとして追加（後に1.5.0に更新） |
| 2025-01-20 | Phase 7.2: LAME 3.100を推奨バージョンとして追加（後に3.100.1に更新） |

---

## 将来のサポート予定

| エンコーダー | バージョン | 予定時期 | 備考 |
|------------|-----------|---------|------|
| Opus | libopus 1.4+ | Phase 8? | 低ビットレート用 |
| AAC (QAAC) | 2.x | Phase 8? | Apple品質 |
| Vorbis | aoTuV | Phase 8? | オープンソース |

---

**最終更新**: 2025年1月20日  
**ArchiveOne バージョン**: Phase 7.1 & 7.2 完了  
**配置状況**: ? FLAC 1.5.0 & LAME 3.100.1 配置完了
