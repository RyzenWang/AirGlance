using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using AirGlance.Core.Files;
using Xunit;

namespace AirGlance.Core.Tests;

/// <summary>
/// The three packaging files advertise the image formats independently: the Linux
/// desktop entry lists MIME types, the macOS bundle lists UTIs and the MSIX manifest
/// lists file extensions. This table is the single list they are checked against, so
/// adding a format to one file and forgetting the others fails here instead of
/// shipping a platform that cannot open something the app supports.
///
/// RAW containers are deliberately absent. They open through the JPEG preview the
/// camera embedded, and the app does not register them as OS handlers.
/// </summary>
public sealed class PlatformMetadataTests
{
    private sealed record PlatformFormat(string Name, string[] Extensions, string LinuxMime, string MacUti);

    private static readonly PlatformFormat[] Formats =
    [
        new("JPEG", [".jpg", ".jpeg", ".jfif"], "image/jpeg", "public.jpeg"),
        new("PNG", [".png"], "image/png", "public.png"),
        new("WebP", [".webp"], "image/webp", "org.webmproject.webp"),
        new("BMP", [".bmp"], "image/bmp", "com.microsoft.bmp"),
        new("GIF", [".gif"], "image/gif", "com.compuserve.gif"),
        new("ICO", [".ico"], "image/x-icon", "com.microsoft.ico"),
        new("TIFF", [".tif", ".tiff"], "image/tiff", "public.tiff"),
        new("AVIF", [".avif"], "image/avif", "public.avif"),
        new("SVG", [".svg"], "image/svg+xml", "public.svg-image"),
        new("PSD/PSB", [".psd", ".psb"], "image/vnd.adobe.photoshop", "com.adobe.photoshop-image")
    ];

    [Fact]
    public void Every_advertised_extension_is_supported_by_the_decoder()
    {
        var advertised = Formats
            .SelectMany(format => format.Extensions)
            .Where(extension => extension != ".avif" || SupportedFormats.SupportsAvif)
            .ToArray();

        Assert.All(advertised, extension => Assert.Contains(extension, SupportedFormats.Extensions));
    }

    [Fact]
    public void Linux_desktop_entry_lists_exactly_the_supported_mime_types()
    {
        var path = Path.Combine(RepositoryRoot(), "packaging", "linux", "airglance.desktop");
        var line = File.ReadLines(path)
            .Single(l => l.StartsWith("MimeType=", StringComparison.Ordinal));
        var actual = line["MimeType=".Length..]
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.Ordinal);
        var expected = Formats.Select(format => format.LinuxMime).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(expected.OrderBy(value => value), actual.OrderBy(value => value));
    }

    [Fact]
    public void Macos_bundle_lists_exactly_the_supported_utis()
    {
        var document = XDocument.Load(Path.Combine(RepositoryRoot(), "packaging", "macos", "Info.plist"));
        var key = document.Descendants("key").Single(element => element.Value == "LSItemContentTypes");
        var array = key.ElementsAfterSelf("array").First();
        var actual = array.Elements("string")
            .Select(element => element.Value)
            .ToHashSet(StringComparer.Ordinal);
        var expected = Formats.Select(format => format.MacUti).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(expected.OrderBy(value => value), actual.OrderBy(value => value));
    }

    [Fact]
    public void Macos_bundle_keeps_the_photoshop_extension_fallbacks()
    {
        var document = XDocument.Load(Path.Combine(RepositoryRoot(), "packaging", "macos", "Info.plist"));
        var key = document.Descendants("key").Single(element => element.Value == "CFBundleTypeExtensions");
        var array = key.ElementsAfterSelf("array").First();
        var actual = array.Elements("string")
            .Select(element => element.Value)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Equal(
            new[] { "psb", "psd" },
            actual.OrderBy(value => value, StringComparer.Ordinal));
    }

    [Fact]
    public void Msix_manifest_associates_exactly_the_advertised_extensions()
    {
        var document = XDocument.Load(Path.Combine(RepositoryRoot(), "packaging", "msix", "AppxManifest.xml"));
        var actual = document
            .Descendants()
            .Where(element => element.Name.LocalName == "FileType")
            .Select(element => element.Value.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var expected = Formats
            .SelectMany(format => format.Extensions)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(
            expected.OrderBy(value => value, StringComparer.OrdinalIgnoreCase),
            actual.OrderBy(value => value, StringComparer.OrdinalIgnoreCase));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AirGlance.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find AirGlance.sln above the test output directory.");
    }
}
