namespace TextTemplateManager.Engine.Profiles;

public enum ProfileErrorCode
{
    InvalidJson,
    UnknownField,
    DuplicateField,
    MissingField,
    WrongType,
    InvalidValue,
    InvalidId,
    ReservedId,
    KindMismatch,
    ReservedName,
    InvalidVersion,
    FormatTooNew,
    AppTooOld,
    FallbackNotAllowed,
    DuplicateSlot,
    SlotMismatch,
    UnknownKey,
    UnknownPlaceholder,
    NotAllowedHere,
    NotSigned,
    UntrustedKey,
    RevokedKey,
    BadSignature,
    InvalidManifest,
    FileMismatch,
    RevokedVersion,
    FileAccess,
    InvalidPackage,
    IdTaken,
    InvalidCatalog,
    OutdatedCatalog,
    DownloadMismatch,
    BlockedByPolicy,
}

/// <summary>Why a profile file was refused. <see cref="Path"/> points at the field ("output.blocks.h"), empty for the
/// file as a whole; <see cref="Detail"/> is the offending value or the expected one. The code lets the UI word it.</summary>
public sealed record ProfileError(ProfileErrorCode Code, string Path, string? Detail = null)
{
    public override string ToString() =>
        $"{Code}{(Path.Length > 0 ? " at " + Path : "")}{(Detail is null ? "" : ": " + Detail)}";
}
