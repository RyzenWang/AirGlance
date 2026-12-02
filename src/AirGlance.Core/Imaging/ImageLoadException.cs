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
    NoCameraPreview,

    /// <summary>A PSD was readable but has no merged composite image to show.</summary>
    NoComposite,

    /// <summary>A supported container holds a variant this build does not decode yet.</summary>
    UnsupportedVariant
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
