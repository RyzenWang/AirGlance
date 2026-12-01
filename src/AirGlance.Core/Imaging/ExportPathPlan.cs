namespace AirGlance.Core.Imaging;

/// <summary>Whether an export folder can be written to right now.</summary>
public enum FolderAvailability
{
    Ready,
    Missing,
    NotWritable
}

/// <summary>
/// The outcome of naming an export: where it goes, what the file will be called after the
/// no-overwrite suffix has been applied, and whether the folder can be written at all.
/// </summary>
public readonly record struct ExportTarget(
    string Folder,
    string RequestedFileName,
    string FileName,
    string Path,
    FolderAvailability Availability)
{
    /// <summary>True when a file with the requested name already existed.</summary>
    public bool Renamed => !string.Equals(FileName, RequestedFileName, StringComparison.Ordinal);

    /// <summary>True when the export may start.</summary>
    public bool CanExport => Availability == FolderAvailability.Ready;
}

/// <summary>
/// Decides where an export copy goes. The dialog used to write next to the original with no
/// way to change it, so the naming rules live here and the dialog only renders the result.
/// </summary>
public static class ExportPathPlan
{
    /// <summary>
    /// The file name to try first: the typed name without its extension, the format's
    /// extension, and the source name as a fallback when the field is empty or unusable.
    /// </summary>
    public static string RequestedFileName(string? typedName, string fallbackBaseName, ExportFormat format)
    {
        var baseName = Path.GetFileNameWithoutExtension((typedName ?? string.Empty).Trim());
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            baseName = baseName.Replace(invalid, '-');
        }

        baseName = baseName.Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = Path.GetFileNameWithoutExtension(fallbackBaseName);
        }

        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = "image";
        }

        return baseName + format.Extension();
    }

    /// <summary>
    /// Names the export and checks the folder. The suffix loop is
    /// <see cref="ImageExporter.NextAvailablePath"/>, so this never overwrites and the suffix
    /// rule stays in one place.
    /// </summary>
    public static ExportTarget Resolve(
        string folder,
        string? typedName,
        string fallbackBaseName,
        ExportFormat format,
        Func<string, FolderAvailability>? probe = null)
    {
        var availability = (probe ?? Probe)(folder);
        var requested = RequestedFileName(typedName, fallbackBaseName, format);

        string full;
        try
        {
            full = Path.GetFullPath(folder);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            full = folder;
        }

        if (availability != FolderAvailability.Ready)
        {
            return new ExportTarget(full, requested, requested, SafeCombine(full, requested), availability);
        }

        var target = ImageExporter.NextAvailablePath(SafeCombine(full, requested));
        return new ExportTarget(full, requested, Path.GetFileName(target), target, availability);
    }

    /// <summary>
    /// Checks that the folder exists and that a file can be created in it. The probe creates a
    /// zero-byte temporary file and removes it again, so a read-only folder or a disconnected
    /// share is reported before the user presses Export instead of after.
    /// </summary>
    public static FolderAvailability Probe(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return FolderAvailability.Missing;
        }

        string full;
        try
        {
            full = Path.GetFullPath(folder);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return FolderAvailability.Missing;
        }

        if (!Directory.Exists(full))
        {
            return FolderAvailability.Missing;
        }

        var probePath = Path.Combine(full, $".airglance-probe-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(
                       probePath,
                       FileMode.CreateNew,
                       FileAccess.Write,
                       FileShare.None,
                       bufferSize: 1,
                       FileOptions.DeleteOnClose))
            {
                stream.WriteByte(0);
            }

            return FolderAvailability.Ready;
        }
        catch (UnauthorizedAccessException)
        {
            return FolderAvailability.NotWritable;
        }
        catch (IOException)
        {
            return FolderAvailability.NotWritable;
        }
        catch (NotSupportedException)
        {
            return FolderAvailability.NotWritable;
        }
        finally
        {
            // DeleteOnClose is not honoured everywhere; a leftover probe file would be rude.
            try
            {
                if (File.Exists(probePath))
                {
                    File.Delete(probePath);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Nothing else to do: the export itself will report the folder if it fails.
            }
        }
    }

    private static string SafeCombine(string folder, string fileName)
    {
        try
        {
            return Path.Combine(folder, fileName);
        }
        catch (ArgumentException)
        {
            return fileName;
        }
    }
}
