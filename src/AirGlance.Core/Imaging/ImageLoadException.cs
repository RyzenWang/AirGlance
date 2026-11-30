namespace AirGlance.Core.Imaging;

public enum ImageLoadFailure
{
    NotFound,
    AccessDenied,
    Unsupported,
    TooLarge,
    Corrupt,
    Unknown,

    /// <summary>A RAW container was readable but held no preview AirGlance can decode.</summary>
    NoCameraPreview
}

/// <summary>A failure the window can explain in the user's language.</summary>
public sealed class ImageLoadException : Exception
{
    public ImageLoadException(ImageLoadFailure failure, string message, string? path = null, string? extension = null, Exception? inner = null)
        : base(message, inner)
    {
        Failure = failure;
        Path = path;
        Extension = extension;
    }

    public ImageLoadFailure Failure { get; }

    public string? Path { get; }

    public string? Extension { get; }
}
