namespace ArchiveOne.Domain.Common;

/// <summary>
/// Standard error codes used throughout the application.
/// </summary>
public static class ErrorCodes
{
    // Drive-related errors
    public const string NoDrive = "NO_DRIVE";
    public const string NoDisc = "NO_DISC";
    public const string DriveNotFound = "DRIVE_NOT_FOUND";
    public const string DriveNotReady = "DRIVE_NOT_READY";
    
    // Read errors
    public const string ReadError = "READ_ERROR";
    public const string ReadTocError = "READ_TOC_ERROR";
    public const string InvalidToc = "INVALID_TOC";
    
    // Disc errors
    public const string InvalidDisc = "INVALID_DISC";
    public const string NoAudioTracks = "NO_AUDIO_TRACKS";
    
    // Operation errors
    public const string InvalidOperation = "INVALID_OPERATION";
    
    // System errors
    public const string UnknownError = "UNKNOWN_ERROR";
    public const string OperationCancelled = "OPERATION_CANCELLED";
}
