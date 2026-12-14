using AirGlance.Core.Files;

namespace AirGlance.Core.Imaging;

/// <summary>Why a candidate assumed CMYK profile was refused.</summary>
public enum CmykAssumptionFailure
{
    None,
    Unreadable,
    NotAnIccProfile,
    NotCmyk,
    UnsupportedProfileForm
}

/// <summary>
/// The press space assumed for a CMYK file that states none of its own.
///
/// <para>
/// Built in is CGATS001 (a CC0 profile modelled on U.S. Web Coated (SWOP) v2). Photoshop
/// does not guess: an untagged CMYK document is shown through its working space, which in
/// many Chinese and Japanese installs is Japan Color 2001 Coated. On a press photograph
/// those two spaces differ by 9.5 code values on average and 26 at worst, so the user can
/// point this at the profile their own Photoshop uses. Files that carry a profile always
/// win over this assumption.
/// </para>
///
/// <para>
/// The current choice is process-wide because decoding is called from everywhere (viewer,
/// thumbnails, benchmarks) without a settings object in reach. The value is an immutable
/// snapshot swapped atomically, so a decode that started before a change finishes with the
/// space it started with.
/// </para>
/// </summary>
public sealed class CmykAssumption
{
    private CmykAssumption(
        string description,
        byte[] bytes,
        IccCmykTransform? transform,
        bool isBuiltIn,
        string? sourcePath)
    {
        Description = description;
        Bytes = bytes;
        Transform = transform;
        IsBuiltIn = isBuiltIn;
        SourcePath = sourcePath;
    }

    /// <summary>CGATS001, the bundled CC0 press space.</summary>
    public static CmykAssumption BuiltIn { get; } = new(
        CmykDefaultProfile.Description,
        CmykDefaultProfile.Bytes,
        null,
        true,
        null);

    // Declared after BuiltIn: static field initialisers run in textual order.
    private static CmykAssumption _current = BuiltIn;

    public static CmykAssumption Current => Volatile.Read(ref _current);

    /// <summary>The name the information panel shows for this space.</summary>
    public string Description { get; }

    /// <summary>The profile bytes: the built-in file, or the user's own bytes for a JPEG.</summary>
    public byte[] Bytes { get; }

    /// <summary>Null for the built-in space, which is evaluated through the sampled press table.</summary>
    internal IccCmykTransform? Transform { get; }

    public bool IsBuiltIn { get; }

    /// <summary>The file the profile came from, or null for the built-in space.</summary>
    public string? SourcePath { get; }

    public static void UseBuiltIn() => Volatile.Write(ref _current, BuiltIn);

    /// <summary>
    /// Makes the profile file at <paramref name="path"/> the assumed space. An empty path
    /// selects the built-in space. On failure the previous choice stays active.
    /// </summary>
    public static CmykAssumptionFailure TryUseFile(string? path, out CmykAssumption? applied)
    {
        applied = null;
        if (string.IsNullOrWhiteSpace(path))
        {
            UseBuiltIn();
            applied = BuiltIn;
            return CmykAssumptionFailure.None;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return CmykAssumptionFailure.Unreadable;
        }

        var failure = TryUse(bytes, path, out applied);
        return failure;
    }

    /// <summary>
    /// Makes <paramref name="profile"/> the assumed space. On failure the previous choice
    /// stays active and <paramref name="applied"/> is null.
    /// </summary>
    public static CmykAssumptionFailure TryUse(byte[] profile, string? sourcePath, out CmykAssumption? applied)
    {
        ArgumentNullException.ThrowIfNull(profile);
        applied = null;

        if (profile.Length < 132 || !profile.AsSpan(36, 4).SequenceEqual("acsp"u8))
        {
            return CmykAssumptionFailure.NotAnIccProfile;
        }

        if (!profile.AsSpan(16, 4).SequenceEqual("CMYK"u8))
        {
            return CmykAssumptionFailure.NotCmyk;
        }

        // The PSD path evaluates the profile's A2B table itself, so the same form the
        // embedded path accepts is required here; anything else would silently fall back
        // to the wrong space for PSDs while JPEGs worked.
        var transform = IccCmykTransform.TryCreate(profile);
        if (transform is null)
        {
            return CmykAssumptionFailure.UnsupportedProfileForm;
        }

        var description = IccProfile.ReadDescription(profile);
        if (string.IsNullOrWhiteSpace(description))
        {
            description = Path.GetFileNameWithoutExtension(sourcePath ?? string.Empty);
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            description = "Custom CMYK";
        }

        var assumption = new CmykAssumption(
            description.Trim(),
            (byte[])profile.Clone(),
            transform,
            false,
            sourcePath);
        Volatile.Write(ref _current, assumption);
        applied = assumption;
        return CmykAssumptionFailure.None;
    }
}
