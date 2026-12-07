using System;
using System.IO;
using AirGlance.Core.Imaging;
using Xunit;

namespace AirGlance.Core.Tests;

public sealed class ImageHeaderReaderTests
{
    [Fact]
    public void Jpeg_header_exposes_coding_details_and_exif()
    {
        var header = ImageHeaderReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "exif-full.jpg"));

        Assert.NotNull(header.Jpeg);
        Assert.False(header.Exif.IsEmpty);
        Assert.NotNull(header.Exif.TakenAt);
        Assert.False(string.IsNullOrEmpty(header.Jpeg!.Subsampling));
    }

    [Fact]
    public void Orientation_fixture_reports_its_tag()
    {
        var header = ImageHeaderReader.Read(Path.Combine(AppContext.BaseDirectory, "Assets", "orientation-6.jpg"));

        Assert.Equal(6, header.Exif.Orientation);
    }
}
