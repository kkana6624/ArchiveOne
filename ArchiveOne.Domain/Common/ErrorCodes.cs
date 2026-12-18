namespace ArchiveOne.Domain.Common;

/// <summary>
/// Standard error codes used throughout the application.
/// </summary>
public static class ErrorCodes
{
    // Drive-related errors
    public const string NoDrive = "NO_DRIVE";
    public const string NoDisc = "NO_DISC";
    public const string DriveNotReady = "DRIVE_NOT_READY";
    
    // Read errors
    public const string ReadError = "READ_ERROR";
    public const string ReadTocError = "READ_TOC_ERROR";
    public const string UnverifiableSector = "UNVERIFIABLE_SECTOR";
    
    // Disc errors
    public const string InvalidDisc = "INVALID_DISC";
    public const string NoAudioTracks = "NO_AUDIO_TRACKS";
    
    // Encoding errors
    public const string EncodingError = "ENCODING_ERROR";
    public const string EncoderInitializationFailed = "ENCODER_INITIALIZATION_FAILED";
    public const string EncodingWriteFailed = "ENCODING_WRITE_FAILED";
    
    // Operation errors
    public const string InvalidOperation = "INVALID_OPERATION";
    
    // System errors
    public const string UnknownError = "UNKNOWN_ERROR";
    public const string OperationCancelled = "OPERATION_CANCELLED";
    
    // Metadata errors (Phase 6)
    public const string MetadataNotFound = "METADATA_NOT_FOUND";
    public const string MetadataServiceError = "METADATA_SERVICE_ERROR";
    
    // Cover Art errors (Phase 6)
    public const string CoverArtNotFound = "COVER_ART_NOT_FOUND";
    public const string CoverArtError = "COVER_ART_ERROR";
    public const string CoverArtDownloadError = "COVER_ART_DOWNLOAD_ERROR";
    
    // Tag errors (Phase 6)
    public const string TagWriteError = "TAG_WRITE_ERROR";
    public const string TagReadError = "TAG_READ_ERROR";
    public const string UnsupportedFormat = "UNSUPPORTED_FORMAT";
    
    // Network errors (Phase 6)
    public const string NetworkError = "NETWORK_ERROR";
    public const string FileNotFound = "FILE_NOT_FOUND";

    // Tag errors: the file carries no ArchiveOne UUID (not an ArchiveOne rip)
    public const string NoArchiveOneId = "NO_ARCHIVEONE_ID";

    // Track errors: a track entry violates its invariants
    public const string InvalidTrack = "INVALID_TRACK";

    // AccurateRip errors: the disc layout cannot be verified (e.g. Mixed Mode, data track first)
    public const string AccurateRipUnsupportedDisc = "ACCURATERIP_UNSUPPORTED_DISC";

    // AccurateRip errors: a dBAR response file is empty or malformed
    public const string AccurateRipInvalidResponse = "ACCURATERIP_INVALID_RESPONSE";

    // Read offset errors: a drive read offset is outside the supported range (ADR 003)
    public const string InvalidReadOffset = "INVALID_READ_OFFSET";

    // AccurateRip errors: the database server answered with a non-success status other than 404
    public const string AccurateRipServiceError = "ACCURATERIP_SERVICE_ERROR";
}
