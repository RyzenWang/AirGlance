using System.Globalization;
using AirGlance.App.Controls;
using AirGlance.App.Imaging;
using AirGlance.App.Rendering;
using AirGlance.App.Services;
using AirGlance.App.Styles;
using AirGlance.Core.Files;
using AirGlance.Core.Imaging;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace AirGlance.App.Views;

public sealed partial class DualCanvasView
{
    private void SetInfoVisible(bool visible)
    {
        ShowChrome();
        _infoVisible = visible;
        if (visible)
        {
            SetFilmstripVisible(false);
        }

        _info.IsVisible = visible;
        UpdateDock();
        if (visible)
        {
            UpdateInfo();
        }
    }

    private void UpdateInfo()
    {
        _infoContent.Children.Clear();
        var pane = Active;
        if (pane.Metadata is not { } metadata)
        {
            var emptyText = new TextBlock
            {
                Text = _services.Localization.T("L.NoImage"),
                Margin = new Thickness(0, 12, 0, 0)
            };
            ThemeResources.SetDynamic(emptyText, TextBlock.ForegroundProperty, "InkSecondary");
            _infoContent.Children.Add(emptyText);
            return;
        }

        AddInfoTitle(_infoContent, metadata.FileName);
        AddInfoSection(_infoContent, _services.Localization.T("L.SectionFile"),
            (_services.Localization.T("L.InfoPath"), metadata.FilePath),
            (_services.Localization.T("L.InfoSize"), FormatBytes(metadata.FileSizeBytes)));
        var imageRows = new List<(string, string)>
        {
            (_services.Localization.T("L.InfoDimensions"), $"{metadata.DisplayWidth} × {metadata.DisplayHeight}"),
            (_services.Localization.T("L.InfoFormat"), metadata.FormatName),
            (_services.Localization.T("L.InfoBitDepth"), metadata.BitDepth.ToString(CultureInfo.InvariantCulture))
        };
        if (!string.IsNullOrWhiteSpace(metadata.ColorModeName))
        {
            imageRows.Add((_services.Localization.T("L.InfoColorMode"), metadata.ColorModeName!));
        }
        if (metadata.ExtraChannelCount > 0)
        {
            imageRows.Add((
                _services.Localization.T("L.InfoExtraChannels"),
                _services.Localization.Format("L.ExtraChannelsNotCompositedFormat", metadata.ExtraChannelCount)));
        }

        if (metadata.HasLargerRawFrame)
        {
            imageRows.Add((
                _services.Localization.T("L.InfoRawFrame"),
                $"{metadata.RawFrameWidth} × {metadata.RawFrameHeight}"));
        }

        AddInfoSection(_infoContent, _services.Localization.T("L.SectionImage"), [.. imageRows]);
        AddInfoSection(_infoContent, _services.Localization.T("L.SectionColor"),
            (
                _services.Localization.T("L.InfoColorSpace"),

                // The pane must not present an assumed press space as the file's own.
                metadata.IccAssumed
                    ? _services.Localization.Format("L.ColorSpaceAssumedFormat", metadata.ColorSpaceDisplay)
                    : metadata.ColorSpaceDisplay));
    }

    private static void AddInfoTitle(StackPanel content, string text)
    {
        content.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 8, 0, 8)
        });
    }

    private static void AddInfoSection(StackPanel content, string title, params (string Label, string Value)[] rows)
    {
        var heading = new TextBlock
        {
            Text = title,
            FontSize = 9,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 10, 0, 4)
        };
        ThemeResources.SetDynamic(heading, TextBlock.ForegroundProperty, "InkTertiary");
        content.Children.Add(heading);
        foreach (var (label, value) in rows)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("82,*"), Margin = new Thickness(0, 2) };
            var labelText = new TextBlock
            {
                Text = label,
                FontSize = 10.5
            };
            ThemeResources.SetDynamic(labelText, TextBlock.ForegroundProperty, "InkSecondary");
            grid.Children.Add(labelText);
            var valueText = new TextBlock
            {
                Text = value,
                FontFamily = new FontFamily("JetBrains Mono, Cascadia Mono, Consolas"),
                FontSize = 9.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap
            };
            Grid.SetColumn(valueText, 1);
            grid.Children.Add(valueText);
            content.Children.Add(grid);
        }
    }
}
