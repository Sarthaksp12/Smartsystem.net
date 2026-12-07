namespace Smartsystem.DTOs;

public sealed record MediaUploadResponse(
    string Message,
    int TranscriptId,
    int ProcessingJobId,
    string Status);
