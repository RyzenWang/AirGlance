using System.Buffers.Binary;
using AirGlance.App.Services;
using AirGlance.App.ViewModels;
using AirGlance.Core.Imaging;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Xunit;

namespace AirGlance.App.Tests;

/// <summary>
/// The assumed CMYK press space: chosen in the settings window, remembered between runs,
/// applied to untagged files, and immediately visible on the image that is open.
/// </summary>
public sealed class CmykAssumptionSettingsTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "airglance-cmyk-" + Guid.NewGuid().ToString("N"));

    public CmykAssumptionSettingsTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "settings"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        Directory.CreateDirectory(Path.Combine(_root, "images"));
        CmykAssumption.UseBuiltIn();
    }

    public void Dispose()
    {
        CmykAssumption.UseBuiltIn();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    private AppServices Services() => new(Path.Combine(_root, "settings"), Path.Combine(_root, "cache"));

    /// <summary>The bundled CGATS001 profile written where the file picker would have put it.</summary>
    private string ProfileFile()
    {
        var path = Path.Combine(_root, "cgats001.icc");
        File.WriteAllBytes(path, CmykAssumption.BuiltIn.Bytes);
        return path;
    }

    [AvaloniaFact]
    public void A_chosen_profile_is_remembered_and_loaded_on_the_next_start()
    {
        var path = ProfileFile();
        using (var services = Services())
        {
            Assert.Equal(CmykAssumptionFailure.None, services.SetAssumedCmykProfile(path));
            Assert.False(CmykAssumption.Current.IsBuiltIn);
            Assert.Equal("uCMY", CmykAssumption.Current.Description);
            Assert.Equal(path, services.Settings.AssumedCmykProfile);
        }

        using (var services = Services())
        {
            // A fresh process reads the settings file: the chosen space is active again.
            Assert.False(CmykAssumption.Current.IsBuiltIn);
            Assert.Equal("uCMY", CmykAssumption.Current.Description);
            Assert.Equal(path, CmykAssumption.Current.SourcePath);

            services.ResetAssumedCmykProfile();
            Assert.True(CmykAssumption.Current.IsBuiltIn);
            Assert.Equal(string.Empty, services.Settings.AssumedCmykProfile);
        }
    }

    [AvaloniaFact]
    public void A_missing_profile_file_falls_back_to_the_builtin_space()
    {
        var path = ProfileFile();
        using (var services = Services())
        {
            Assert.Equal(CmykAssumptionFailure.None, services.SetAssumedCmykProfile(path));
        }

        File.Delete(path);

        using (var services = Services())
        {
            Assert.True(CmykAssumption.Current.IsBuiltIn);
            Assert.Equal(path, services.Settings.AssumedCmykProfile);

            // The settings window says why the remembered file is not in use.
            var viewModel = new SettingsViewModel(services);
            Assert.Contains("CGATS001", viewModel.AssumedCmykStatus);
            Assert.False(viewModel.HasCustomCmykProfile);
            Assert.False(string.IsNullOrEmpty(viewModel.AssumedCmykMessage));
        }
    }

    [AvaloniaFact]
    public void An_unusable_file_is_refused_without_touching_the_current_choice()
    {
        var path = ProfileFile();
        using var services = Services();
        services.SetAssumedCmykProfile(path);

        var invalid = Path.Combine(_root, "not-a-profile.icc");
        File.WriteAllText(invalid, "plain text");

        Assert.Equal(CmykAssumptionFailure.NotAnIccProfile, services.SetAssumedCmykProfile(invalid));
        Assert.Equal("uCMY", CmykAssumption.Current.Description);
        Assert.Equal(path, services.Settings.AssumedCmykProfile);

        var viewModel = new SettingsViewModel(services);
        viewModel.SetAssumedCmykProfile(invalid);
        Assert.Equal(services.Localization.T("L.AssumedCmykNotIcc"), viewModel.AssumedCmykMessage);
        Assert.Equal("uCMY", CmykAssumption.Current.Description);
        Assert.True(viewModel.HasCustomCmykProfile);
    }

    [AvaloniaFact]
    public void The_settings_view_model_follows_pick_and_reset()
    {
        using var services = Services();
        services.SetLanguage(LocalizationService.English);
        var viewModel = new SettingsViewModel(services);
        Assert.Contains("CGATS001", viewModel.AssumedCmykStatus);
        Assert.False(viewModel.HasCustomCmykProfile);

        viewModel.SetAssumedCmykProfile(ProfileFile());

        Assert.Contains("uCMY", viewModel.AssumedCmykStatus);
        Assert.True(viewModel.HasCustomCmykProfile);
        Assert.Equal(Path.Combine(_root, "cgats001.icc"), viewModel.AssumedCmykSource);
        Assert.Contains("uCMY", viewModel.AssumedCmykMessage);

        viewModel.ResetAssumedCmykProfileCommand.Execute(null);

        Assert.Contains("CGATS001", viewModel.AssumedCmykStatus);
        Assert.False(viewModel.HasCustomCmykProfile);
        Assert.Equal(string.Empty, viewModel.AssumedCmykSource);
        Assert.True(CmykAssumption.Current.IsBuiltIn);
    }

    [AvaloniaFact]
    public async Task Changing_the_assumed_space_re_renders_the_open_image()
    {
        var image = Path.Combine(_root, "images", "magenta-yellow.psd");
        File.WriteAllBytes(image, BuildUntaggedCmykPsd());
        var profile = ProfileFile();

        using var services = Services();
        services.SetLanguage(LocalizationService.English);
        using var viewModel = new MainWindowViewModel(services);

        await viewModel.OpenPathAsync(image);
        Assert.True(viewModel.HasImage);
        Assert.Equal("CGATS001", viewModel.Metadata!.ConvertedThroughIccName);

        services.SetAssumedCmykProfile(profile);

        await WaitUntilAsync(() => viewModel.Metadata?.ConvertedThroughIccName == "uCMY");
        Assert.True(viewModel.Metadata!.IccAssumed);
        Assert.StartsWith("uCMY", viewModel.Metadata.ColorSpaceDisplay);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMilliseconds = 8_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Assert.True(condition(), "Timed out waiting for the re-render.");
    }

    /// <summary>An 8 x 8 CMYK PSD with no profile: every pixel is magenta + yellow ink.</summary>
    private static byte[] BuildUntaggedCmykPsd()
    {
        using var stream = new MemoryStream();
        stream.Write("8BPS"u8);
        WriteBigEndian(stream, 1, 2);
        stream.Write(new byte[6]);
        WriteBigEndian(stream, 4, 2);
        WriteBigEndian(stream, 8, 4);
        WriteBigEndian(stream, 8, 4);
        WriteBigEndian(stream, 8, 2);
        WriteBigEndian(stream, 4, 2);
        WriteBigEndian(stream, 0, 4);
        WriteBigEndian(stream, 0, 4);
        WriteBigEndian(stream, 0, 4);
        WriteBigEndian(stream, 0, 2);

        // Stored inverted: cyan and black carry no ink (255), magenta and yellow are full (0).
        stream.Write(Enumerable.Repeat((byte)255, 8 * 8).ToArray());
        stream.Write(Enumerable.Repeat((byte)0, 8 * 8).ToArray());
        stream.Write(Enumerable.Repeat((byte)0, 8 * 8).ToArray());
        stream.Write(Enumerable.Repeat((byte)255, 8 * 8).ToArray());
        return stream.ToArray();
    }

    private static void WriteBigEndian(Stream target, int value, int length)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)value);
        target.Write(buffer[(4 - length)..]);
    }
}
