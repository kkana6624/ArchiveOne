# Phase 6: メタデータ取得機能 - 詳細設計書

**最終更新:** 2025年1月  
**ステータス:** 設計中 ??  
**対象バージョン:** ArchiveOne v0.6.0

---

## ?? 目次

1. [概要](#概要)
2. [アーキテクチャ設計](#アーキテクチャ設計)
3. [データモデル詳細](#データモデル詳細)
4. [MusicBrainz統合](#musicbrainz統合)
5. [タグ書き込み戦略](#タグ書き込み戦略)
6. [UUID Anchor System](#uuid-anchor-system)
7. [エラーハンドリング](#エラーハンドリング)
8. [実装計画](#実装計画)
9. [テスト戦略](#テスト戦略)

---

## 概要

### 目的
CDのTOC情報からMusicBrainzでメタデータを自動取得し、リッピング後のファイルに以下を埋め込む：
- **基本メタデータ**: アーティスト、アルバム、トラック名、年
- **MusicBrainz識別子**: Release ID, Recording ID, Artist ID
- **ArchiveOne UUID**: ファイル追跡用の一意識別子
- **カバーアート**: アルバムジャケット画像

### 設計原則
- ? **Clean Architecture**: レイヤー間の依存性を厳密に管理
- ? **Testability First**: 全てのロジックをモック可能に
- ? **Result Pattern**: 例外を使わないエラーハンドリング
- ? **Immutability**: ドメインモデルは不変
- ? **Fail-Safe**: 部分的な失敗（例: カバーアート取得失敗）でも処理継続

---

## アーキテクチャ設計

### レイヤー別責務

```
┌─────────────────────────────────────────────────────────────┐
│ Presentation Layer (UI)                                     │
├─────────────────────────────────────────────────────────────┤
│ ViewModels/                                                 │
│ ├── MetadataViewModel.cs        ← UI状態管理               │
│ └── MetadataSearchResultVM.cs   ← 検索結果表示用           │
│                                                             │
│ Views/                                                      │
│ └── MetadataView.xaml           ← メタデータ編集UI         │
└─────────────────────────────────────────────────────────────┘
                         ↓ uses
┌─────────────────────────────────────────────────────────────┐
│ Application Layer (Use Cases)                               │
├─────────────────────────────────────────────────────────────┤
│ Services/                                                   │
│ ├── MetadataService.cs          ← ビジネスロジック         │
│ └── MetadataMatchingService.cs  ← 自動マッチング           │
│                                                             │
│ Interfaces/                                                 │
│ ├── IMusicBrainzClient.cs       ? 既存                    │
│ ├── ITagWriter.cs                ? 既存                    │
│ └── ICoverArtProvider.cs         ?? 新規                   │
└─────────────────────────────────────────────────────────────┘
                         ↓ depends on
┌─────────────────────────────────────────────────────────────┐
│ Domain Layer (Core)                                         │
├─────────────────────────────────────────────────────────────┤
│ Entities/                                                   │
│ ├── Release.cs                   ? 既存                    │
│ ├── Recording.cs                 ? 既存                    │
│ ├── TrackMetadata.cs             ? 既存                    │
│ └── CoverArt.cs                  ?? 新規                   │
│                                                             │
│ Services/                                                   │
│ └── DiscIdCalculator.cs          ? 既存・完成              │
└─────────────────────────────────────────────────────────────┘
                         ↑ implements
┌─────────────────────────────────────────────────────────────┐
│ Infrastructure Layer (External Dependencies)                │
├─────────────────────────────────────────────────────────────┤
│ Metadata/                                                   │
│ ├── MusicBrainzClient.cs         ?? HttpClient実装         │
│ ├── CoverArtArchiveClient.cs     ?? Cover Art API          │
│ └── TagLibWriter.cs               ?? TagLib# ラッパー       │
└─────────────────────────────────────────────────────────────┘
```

### 既存コンポーネント ?

以下のコンポーネントは既に実装済みで、テスト済みです：

| コンポーネント | 場所 | ステータス |
|--------------|------|----------|
| `Release` | Domain/Entities | ? 完成 |
| `Recording` | Domain/Entities | ? 完成 |
| `TrackMetadata` | Domain/Entities | ? 完成 (UUID対応済み) |
| `DiscIdCalculator` | Domain/Services | ? 完成・テスト済み |
| `IMusicBrainzClient` | Application/Interfaces | ? 定義済み |
| `ITagWriter` | Application/Interfaces | ? 定義済み |

---

## データモデル詳細

### 1. CoverArt (新規追加)

```csharp
// ArchiveOne.Domain/Entities/CoverArt.cs
namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents album cover artwork.
/// </summary>
public readonly record struct CoverArt
{
    /// <summary>
    /// Gets the MusicBrainz release ID this cover art belongs to.
    /// </summary>
    public required string ReleaseId { get; init; }
    
    /// <summary>
    /// Gets the cover art URL.
    /// </summary>
    public required string Url { get; init; }
    
    /// <summary>
    /// Gets the image MIME type (e.g., "image/jpeg", "image/png").
    /// </summary>
    public string? MimeType { get; init; }
    
    /// <summary>
    /// Gets the image data.
    /// </summary>
    public byte[]? ImageData { get; init; }
    
    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int? Width { get; init; }
    
    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int? Height { get; init; }
    
    /// <summary>
    /// Gets whether this is a front cover.
    /// </summary>
    public bool IsFront { get; init; } = true;
    
    /// <summary>
    /// Creates a CoverArt with validation.
    /// </summary>
    public static Result<CoverArt> Create(
        string releaseId, 
        string url, 
        byte[]? imageData = null)
    {
        if (string.IsNullOrWhiteSpace(releaseId))
        {
            return new Error(
                ErrorCodes.InvalidMetadata, 
                "Release ID cannot be empty");
        }
        
        if (string.IsNullOrWhiteSpace(url))
        {
            return new Error(
                ErrorCodes.InvalidMetadata, 
                "Cover art URL cannot be empty");
        }
        
        return new CoverArt
        {
            ReleaseId = releaseId,
            Url = url,
            ImageData = imageData
        };
    }
}
```

### 2. MetadataSearchResult (新規追加)

```csharp
// ArchiveOne.Domain/Entities/MetadataSearchResult.cs
namespace ArchiveOne.Domain.Entities;

/// <summary>
/// Represents a metadata search result with confidence score.
/// </summary>
public readonly record struct MetadataSearchResult
{
    /// <summary>
    /// Gets the release information.
    /// </summary>
    public required Release Release { get; init; }
    
    /// <summary>
    /// Gets the confidence score (0.0 - 1.0).
    /// Higher score means better match.
    /// </summary>
    public double ConfidenceScore { get; init; }
    
    /// <summary>
    /// Gets the matching criteria explanation.
    /// </summary>
    public string? MatchExplanation { get; init; }
    
    /// <summary>
    /// Gets whether this is an exact match (DiscID matched).
    /// </summary>
    public bool IsExactMatch { get; init; }
}
```

### 3. TrackMetadata の拡張フィールド

既存の `TrackMetadata` は既に以下をサポート：
- ? `ArchiveOneId` (Guid) - UUID Anchor用
- ? `MusicBrainzRecordingId` (string) - MusicBrainz Recording UUID
- ? `MusicBrainzReleaseId` (string) - MusicBrainz Release UUID
- ? `MusicBrainzArtistId` (string) - MusicBrainz Artist UUID
- ? `Isrc` (string) - ISRC コード
- ? `Barcode` (string) - バーコード
- ? `CatalogNumber` (string) - カタログ番号

**追加不要！** 既存の設計で十分です。

---

## MusicBrainz統合

### API仕様

#### ベースURL
```
https://musicbrainz.org/ws/2/
```

#### User-Agent ポリシー
MusicBrainzは User-Agent の設定を**必須**としています。

```
ArchiveOne/0.6.0 (https://github.com/yourorg/archiveone; contact@example.com)
```

#### Rate Limiting
- **基本制限**: 平均1リクエスト/秒
- **バースト許容**: 10秒間で最大50リクエスト
- **429 Too Many Requests 対応**: 指数バックオフでリトライ

### エンドポイント設計

#### 1. DiscID Lookup

**エンドポイント:**
```http
GET /ws/2/discid/{discid}?inc=recordings+artist-credits+release-groups
```

**レスポンス例:**
```json
{
  "releases": [
    {
      "id": "123e4567-e89b-12d3-a456-426614174000",
      "title": "Abbey Road",
      "artist-credit": [
        {
          "name": "The Beatles",
          "artist": {
            "id": "b10bbbfc-cf9e-42e0-be17-e2c3e1d2600d",
            "name": "The Beatles"
          }
        }
      ],
      "date": "1969-09-26",
      "country": "GB",
      "barcode": "5099969945250",
      "media": [
        {
          "format": "CD",
          "track-count": 17,
          "tracks": [
            {
              "id": "track-123",
              "position": 1,
              "title": "Come Together",
              "length": 259000,
              "recording": {
                "id": "rec-123",
                "title": "Come Together",
                "isrcs": ["GBAYE0601680"]
              }
            }
          ]
        }
      ]
    }
  ]
}
```

#### 2. Cover Art Archive

**エンドポイント:**
```http
GET https://coverartarchive.org/release/{mbid}/front-500
```

**サイズバリエーション:**
- `/front` - オリジナルサイズ
- `/front-250` - 250px
- `/front-500` - 500px (推奨)
- `/front-1200` - 1200px

### Implementation: MusicBrainzClient

```csharp
// ArchiveOne.Infrastructure/Metadata/MusicBrainzClient.cs
using System.Net.Http.Json;
using System.Text.Json;
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace ArchiveOne.Infrastructure.Metadata;

public sealed class MusicBrainzClient : IMusicBrainzClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<MusicBrainzClient> _logger;
    private readonly SemaphoreSlim _rateLimiter = new(1, 1);
    private DateTime _lastRequestTime = DateTime.MinValue;
    
    private const string BaseUrl = "https://musicbrainz.org/ws/2/";
    private const string CoverArtBaseUrl = "https://coverartarchive.org/";
    private const int MinRequestIntervalMs = 1000; // 1 second
    
    public MusicBrainzClient(HttpClient httpClient, ILogger<MusicBrainzClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        
        // Set required User-Agent
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "ArchiveOne/0.6.0 (https://github.com/yourorg/archiveone; contact@example.com)"
        );
    }
    
    public async Task<Result<IReadOnlyList<Release>>> LookupDiscAsync(
        string discId, 
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);
            
            var url = $"{BaseUrl}discid/{discId}?inc=recordings+artist-credits+release-groups&fmt=json";
            
            _logger.LogInformation("Querying MusicBrainz for DiscID: {DiscId}", discId);
            
            var response = await _httpClient.GetAsync(url, cancellationToken);
            
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    _logger.LogWarning("No releases found for DiscID: {DiscId}", discId);
                    return new Error(
                        ErrorCodes.MetadataNotFound, 
                        "No releases found in MusicBrainz database"
                    );
                }
                
                return new Error(
                    ErrorCodes.MetadataServiceError, 
                    $"MusicBrainz API error: {response.StatusCode}"
                );
            }
            
            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var releases = ParseReleases(json, discId);
            
            _logger.LogInformation("Found {Count} release(s) for DiscID: {DiscId}", 
                releases.Count, discId);
            
            return releases;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Network error querying MusicBrainz");
            return new Error(
                ErrorCodes.NetworkError, 
                "Failed to connect to MusicBrainz"
            );
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error querying MusicBrainz");
            return new Error(
                ErrorCodes.UnexpectedError, 
                $"MusicBrainz query failed: {ex.Message}"
            );
        }
    }
    
    public async Task<Result<string>> GetCoverArtUrlAsync(
        string releaseId, 
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);
            
            var url = $"{CoverArtBaseUrl}release/{releaseId}";
            
            _logger.LogInformation("Checking cover art for release: {ReleaseId}", releaseId);
            
            // HEAD request to check if cover art exists
            var response = await _httpClient.SendAsync(
                new HttpRequestMessage(HttpMethod.Head, url), 
                cancellationToken
            );
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("No cover art found for release: {ReleaseId}", releaseId);
                return new Error(
                    ErrorCodes.CoverArtNotFound, 
                    "No cover art available"
                );
            }
            
            // Return front-500 URL (500px version)
            var coverArtUrl = $"{url}/front-500";
            return coverArtUrl;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking cover art");
            return new Error(
                ErrorCodes.CoverArtError, 
                $"Cover art check failed: {ex.Message}"
            );
        }
    }
    
    public async Task<Result<byte[]>> DownloadCoverArtAsync(
        string coverArtUrl, 
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnforceRateLimitAsync(cancellationToken);
            
            _logger.LogInformation("Downloading cover art from: {Url}", coverArtUrl);
            
            var imageData = await _httpClient.GetByteArrayAsync(coverArtUrl, cancellationToken);
            
            _logger.LogInformation("Downloaded cover art: {Size} bytes", imageData.Length);
            
            return imageData;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error downloading cover art");
            return new Error(
                ErrorCodes.CoverArtDownloadError, 
                $"Cover art download failed: {ex.Message}"
            );
        }
    }
    
    /// <summary>
    /// Enforces MusicBrainz rate limiting (1 request per second).
    /// </summary>
    private async Task EnforceRateLimitAsync(CancellationToken cancellationToken)
    {
        await _rateLimiter.WaitAsync(cancellationToken);
        
        try
        {
            var timeSinceLastRequest = DateTime.UtcNow - _lastRequestTime;
            var delay = MinRequestIntervalMs - (int)timeSinceLastRequest.TotalMilliseconds;
            
            if (delay > 0)
            {
                _logger.LogDebug("Rate limiting: waiting {Delay}ms", delay);
                await Task.Delay(delay, cancellationToken);
            }
            
            _lastRequestTime = DateTime.UtcNow;
        }
        finally
        {
            _rateLimiter.Release();
        }
    }
    
    /// <summary>
    /// Parses MusicBrainz JSON response into Release objects.
    /// </summary>
    private IReadOnlyList<Release> ParseReleases(string json, string discId)
    {
        // JSON parsing logic using System.Text.Json
        // TODO: Implement robust JSON parsing
        var releases = new List<Release>();
        
        // ... parsing logic ...
        
        return releases;
    }
}
```

---

## タグ書き込み戦略

### 対応フォーマット

| フォーマット | タグ形式 | ライブラリ | 対応状況 |
|------------|---------|----------|---------|
| **MP3** | ID3v2.4 | TagLib# | ?? 実装予定 |
| **FLAC** | Vorbis Comment | TagLib# | ?? 実装予定 |
| **WAV** | RIFF INFO | TagLib# | ?? 実装予定 |

### タグマッピング

#### 標準タグ

| フィールド | ID3v2 | Vorbis Comment | RIFF INFO |
|-----------|-------|----------------|-----------|
| Title | TIT2 | TITLE | INAM |
| Artist | TPE1 | ARTIST | IART |
| Album | TALB | ALBUM | IPRD |
| Album Artist | TPE2 | ALBUMARTIST | - |
| Track Number | TRCK | TRACKNUMBER | IPRT |
| Year | TDRC | DATE | ICRD |
| Genre | TCON | GENRE | IGNR |
| Comment | COMM | COMMENT | ICMT |

#### カスタムタグ (UUID Anchor)

MusicBrainz由来のキーは[MusicBrainz Picardのタグ対応表](https://picard-docs.musicbrainz.org/en/appendices/tag_mapping.html)に合わせる。WAVはID3v2チャンクに書く。

| 目的 | ID3v2 | Vorbis Comment | RIFF INFO | 旧キー（読み取りのみ） |
|-----|-------|----------------|-----------|------------------------|
| ArchiveOne UUID | TXXX:ARCHIVEONE_UUID | ARCHIVEONE_UUID | - | - |
| MusicBrainz Recording ID | UFID:http://musicbrainz.org | MUSICBRAINZ_TRACKID | - | MUSICBRAINZ_RECORDINGID |
| MusicBrainz Release ID | TXXX:MusicBrainz Album Id | MUSICBRAINZ_ALBUMID | - | MUSICBRAINZ_RELEASEID |
| MusicBrainz Artist ID | TXXX:MusicBrainz Artist Id | MUSICBRAINZ_ARTISTID | - | TXXX:MUSICBRAINZ_ARTISTID |
| ISRC | TSRC | ISRC | - | TXXX:ISRC |
| Label | TPUB | LABEL | - | TXXX:LABEL |
| Catalog Number | TXXX:CATALOGNUMBER | CATALOGNUMBER | - | - |
| Barcode | TXXX:BARCODE | BARCODE | - | - |

読み取りは標準キーを優先し、なければ旧キーを読む。書き込み時は旧キーを削除する（新しい値がなければ既存の値を標準キーへ移す）。

### Implementation: TagLibWriter

```csharp
// ArchiveOne.Infrastructure/Metadata/TagLibWriter.cs
using ArchiveOne.Application.Interfaces;
using ArchiveOne.Domain.Common;
using ArchiveOne.Domain.Entities;
using Microsoft.Extensions.Logging;
using TagLib;

namespace ArchiveOne.Infrastructure.Metadata;

public sealed class TagLibWriter : ITagWriter
{
    private readonly ILogger<TagLibWriter> _logger;
    
    public IReadOnlyList<string> SupportedExtensions { get; } = 
        new[] { ".mp3", ".flac", ".wav" };
    
    public TagLibWriter(ILogger<TagLibWriter> logger)
    {
        _logger = logger;
    }
    
    public Result WriteMetadata(string filePath, TrackMetadata metadata)
    {
        try
        {
            if (!System.IO.File.Exists(filePath))
            {
                return new Error(
                    ErrorCodes.FileNotFound, 
                    $"File not found: {filePath}"
                );
            }
            
            var extension = Path.GetExtension(filePath).ToLowerInvariant();
            if (!SupportedExtensions.Contains(extension))
            {
                return new Error(
                    ErrorCodes.UnsupportedFormat, 
                    $"Unsupported file format: {extension}"
                );
            }
            
            _logger.LogInformation("Writing metadata to: {File}", filePath);
            
            using var file = TagLib.File.Create(filePath);
            var tag = file.Tag;
            
            // Standard tags
            tag.Title = metadata.Title;
            tag.Performers = new[] { metadata.Artist };
            tag.Album = metadata.Album;
            tag.AlbumArtists = metadata.AlbumArtist != null 
                ? new[] { metadata.AlbumArtist } 
                : null;
            tag.Track = (uint)metadata.TrackNumber;
            tag.TrackCount = metadata.TotalTracks.HasValue 
                ? (uint)metadata.TotalTracks.Value 
                : 0;
            tag.Disc = metadata.DiscNumber.HasValue 
                ? (uint)metadata.DiscNumber.Value 
                : 0;
            tag.DiscCount = metadata.TotalDiscs.HasValue 
                ? (uint)metadata.TotalDiscs.Value 
                : 0;
            tag.Year = metadata.Year.HasValue 
                ? (uint)metadata.Year.Value 
                : 0;
            tag.Genres = metadata.Genre != null 
                ? new[] { metadata.Genre } 
                : null;
            tag.Comment = metadata.Comment;
            
            // Custom tags (UUID Anchor System)
            WriteCustomTag(file, "ARCHIVEONE_UUID", metadata.ArchiveOneId.ToString());
            
            if (metadata.MusicBrainzRecordingId != null)
            {
                WriteCustomTag(file, "MUSICBRAINZ_RECORDINGID", metadata.MusicBrainzRecordingId);
            }
            
            if (metadata.MusicBrainzReleaseId != null)
            {
                WriteCustomTag(file, "MUSICBRAINZ_RELEASEID", metadata.MusicBrainzReleaseId);
            }
            
            if (metadata.Isrc != null)
            {
                WriteCustomTag(file, "ISRC", metadata.Isrc);
            }
            
            file.Save();
            
            _logger.LogInformation("Successfully wrote metadata to: {File}", filePath);
            
            return Result.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write metadata to: {File}", filePath);
            return new Error(
                ErrorCodes.TagWriteError, 
                $"Tag write failed: {ex.Message}"
            );
        }
    }
    
    public Result<TrackMetadata> ReadMetadata(string filePath)
    {
        try
        {
            if (!System.IO.File.Exists(filePath))
            {
                return new Error(
                    ErrorCodes.FileNotFound, 
                    $"File not found: {filePath}"
                );
            }
            
            _logger.LogInformation("Reading metadata from: {File}", filePath);
            
            using var file = TagLib.File.Create(filePath);
            var tag = file.Tag;
            
            // Extract ArchiveOne UUID
            var uuidString = ReadCustomTag(file, "ARCHIVEONE_UUID");
            if (!Guid.TryParse(uuidString, out var archiveOneId))
            {
                return new Error(
                    ErrorCodes.InvalidMetadata, 
                    "Missing or invalid ARCHIVEONE_UUID"
                );
            }
            
            var metadata = new TrackMetadata
            {
                Title = tag.Title ?? "Unknown",
                Artist = tag.FirstPerformer ?? "Unknown",
                Album = tag.Album ?? "Unknown",
                AlbumArtist = tag.FirstAlbumArtist,
                TrackNumber = (int)tag.Track,
                TotalTracks = tag.TrackCount > 0 ? (int)tag.TrackCount : null,
                DiscNumber = tag.Disc > 0 ? (int)tag.Disc : null,
                TotalDiscs = tag.DiscCount > 0 ? (int)tag.DiscCount : null,
                Year = tag.Year > 0 ? (int)tag.Year : null,
                Genre = tag.FirstGenre,
                Duration = file.Properties.Duration,
                ArchiveOneId = archiveOneId,
                MusicBrainzRecordingId = ReadCustomTag(file, "MUSICBRAINZ_RECORDINGID"),
                MusicBrainzReleaseId = ReadCustomTag(file, "MUSICBRAINZ_RELEASEID"),
                Isrc = ReadCustomTag(file, "ISRC"),
                Comment = tag.Comment
            };
            
            return metadata;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read metadata from: {File}", filePath);
            return new Error(
                ErrorCodes.TagReadError, 
                $"Tag read failed: {ex.Message}"
            );
        }
    }
    
    private void WriteCustomTag(TagLib.File file, string key, string value)
    {
        if (file.Tag is TagLib.Id3v2.Tag id3Tag)
        {
            // ID3v2: TXXX frame
            var frame = TagLib.Id3v2.UserTextInformationFrame.Get(
                id3Tag, key, true);
            frame.Text = new[] { value };
        }
        else if (file.Tag is TagLib.Ogg.XiphComment vorbisTag)
        {
            // Vorbis Comment: Custom field
            vorbisTag.SetField(key, value);
        }
        // WAV (RIFF INFO) doesn't support custom tags natively
    }
    
    private string? ReadCustomTag(TagLib.File file, string key)
    {
        if (file.Tag is TagLib.Id3v2.Tag id3Tag)
        {
            var frame = TagLib.Id3v2.UserTextInformationFrame.Get(
                id3Tag, key, false);
            return frame?.Text.FirstOrDefault();
        }
        else if (file.Tag is TagLib.Ogg.XiphComment vorbisTag)
        {
            return vorbisTag.GetFirstField(key);
        }
        
        return null;
    }
}
```

---

## UUID Anchor System

### 概念

ファイルパスに依存しない永続的なファイル識別システム。

```
┌──────────────────────────────────────────┐
│ リッピング時                              │
├──────────────────────────────────────────┤
│ 1. Guid生成: 550e8400-e29b-41d4-a716... │
│ 2. ファイル書き込み (Track01.flac)       │
│ 3. タグ埋め込み: ARCHIVEONE_UUID         │
│ 4. DB保存: { UUID, Path, Hash }         │
└──────────────────────────────────────────┘
           ↓ ユーザーがファイル移動
┌──────────────────────────────────────────┐
│ スキャン時                                │
├──────────────────────────────────────────┤
│ 1. タグ読み取り: ARCHIVEONE_UUID         │
│ 2. DB検索: UUID一致                      │
│ 3. パス更新: 新しい場所を記録             │
│ ? ファイルを見失わない！                 │
└──────────────────────────────────────────┘
```

### データベーススキーマ (将来)

```sql
CREATE TABLE TrackedFiles (
    ArchiveOneId UUID PRIMARY KEY,
    FilePath TEXT NOT NULL,
    FileName TEXT NOT NULL,
    FileHash TEXT NOT NULL,
    MusicBrainzRecordingId TEXT,
    MusicBrainzReleaseId TEXT,
    LastScanned TIMESTAMP,
    Created TIMESTAMP
);

CREATE INDEX idx_filepath ON TrackedFiles(FilePath);
CREATE INDEX idx_filehash ON TrackedFiles(FileHash);
```

**Note:** Phase 6では SQLite または JSON ファイルで実装予定。

---

## エラーハンドリング

### エラーコード体系

```csharp
// ArchiveOne.Domain/Common/ErrorCodes.cs (追加)
public static class ErrorCodes
{
    // ... 既存のコード ...
    
    // Metadata errors
    public const string MetadataNotFound = "METADATA_NOT_FOUND";
    public const string MetadataServiceError = "METADATA_SERVICE_ERROR";
    public const string InvalidMetadata = "INVALID_METADATA";
    
    // Cover Art errors
    public const string CoverArtNotFound = "COVER_ART_NOT_FOUND";
    public const string CoverArtError = "COVER_ART_ERROR";
    public const string CoverArtDownloadError = "COVER_ART_DOWNLOAD_ERROR";
    
    // Tag errors
    public const string TagWriteError = "TAG_WRITE_ERROR";
    public const string TagReadError = "TAG_READ_ERROR";
    public const string UnsupportedFormat = "UNSUPPORTED_FORMAT";
}
```

### エラーハンドリング戦略

| エラー種別 | 処理方法 | UI表示 |
|----------|---------|--------|
| MusicBrainz接続失敗 | リトライ3回 | "ネットワークエラー: 再試行してください" |
| DiscID not found | 手動検索へフォールバック | "自動検索失敗: 手動で検索してください" |
| カバーアート取得失敗 | 処理継続 (カバーアートなしで進行) | "カバーアート取得失敗 (省略可)" |
| タグ書き込み失敗 | エラーログ、ユーザーに警告 | "タグ書き込みエラー: {ファイル名}" |

---

## 実装計画

### Phase 6.1: ドメインモデル拡張 (2h)

? **完了済み:**
- `Release`
- `Recording`
- `TrackMetadata`
- `DiscIdCalculator`

?? **新規追加:**
- [ ] `CoverArt.cs`
- [ ] `MetadataSearchResult.cs`
- [ ] エラーコード追加

### Phase 6.2: Infrastructure - MusicBrainz Client (6h)

- [ ] `MusicBrainzClient.cs` 実装
- [ ] JSON パーサー実装
- [ ] Rate Limiting 実装
- [ ] リトライロジック実装

### Phase 6.3: Infrastructure - TagLib# 統合 (4h)

- [ ] NuGet パッケージ追加: `TagLibSharp`
- [ ] `TagLibWriter.cs` 実装
- [ ] ID3v2 タグ書き込み
- [ ] Vorbis Comment 書き込み
- [ ] UUID Anchor 埋め込み

### Phase 6.4: Application - MetadataService (4h)

- [ ] `MetadataService.cs` 実装
- [ ] DiscID → Release 検索
- [ ] Release → TrackMetadata 変換
- [ ] Cover Art ダウンロード

### Phase 6.5: Presentation - UI実装 (6h)

- [ ] `MetadataViewModel.cs` 拡張
- [ ] `MetadataView.xaml` 実装
- [ ] 検索結果表示
- [ ] カバーアート表示
- [ ] 手動編集機能

---

## テスト戦略

### Unit Tests

#### Domain Layer
```csharp
// CoverArt作成テスト
[Fact]
public void CoverArt_Create_ShouldSucceed_WithValidData();

[Fact]
public void CoverArt_Create_ShouldFail_WithInvalidReleaseId();
```

#### Infrastructure Layer
```csharp
// MusicBrainzClient (Mockなし・実API)
[Fact(Skip = "Integration test - requires network")]
public async Task LookupDiscAsync_ShouldReturnReleases_ForKnownDiscId();

// TagLibWriter (実ファイル)
[Fact]
public void WriteMetadata_ShouldEmbedUUID_InMp3File();

[Fact]
public void ReadMetadata_ShouldExtractUUID_FromFlacFile();
```

### Integration Tests

```csharp
// End-to-End: Disc → DiscID → MusicBrainz → Tags
[Fact(Skip = "Manual test - requires CD")]
public async Task CompleteMetadataWorkflow_ShouldSucceed();
```

### Test Data

#### Known DiscIDs for Testing
```csharp
public static class TestDiscIds
{
    // The Beatles - Abbey Road (1969)
    public const string AbbeyRoad = "IeldkVfIh1wep_M8CMuDvMUWsqM-";
    
    // Pink Floyd - The Dark Side of the Moon (1973)
    public const string DarkSide = "EKrKgLPjQixJS_zNOuC.3qHO3rE-";
}
```

---

## 次のステップ

### 短期 (Phase 6.1 開始)
1. [ ] `CoverArt.cs` エンティティ作成
2. [ ] `MetadataSearchResult.cs` 作成
3. [ ] ErrorCodes 追加
4. [ ] 単体テスト作成

### 中期 (Phase 6.2-6.4)
1. [ ] MusicBrainzClient 実装
2. [ ] TagLibWriter 実装
3. [ ] MetadataService 実装

### 長期 (Phase 6.5)
1. [ ] UI実装
2. [ ] 統合テスト
3. [ ] ユーザーマニュアル作成

---

**更新履歴:**
- 2025/01: 初版作成
