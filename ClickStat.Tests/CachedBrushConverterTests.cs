using System.Globalization;
using System.Windows.Media;
using ClickStat.Presentation.Converters;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class CachedBrushConverterTests
{
    [Theory]
    [InlineData(0, 34, 35, 51)]
    [InlineData(1, 85, 153, 255)]
    [InlineData(3, 102, 221, 85)]
    [InlineData(5, 255, 221, 85)]
    [InlineData(7, 255, 153, 85)]
    [InlineData(9, 255, 85, 85)]
    public Task Heatmap_PreservesColorsAndReusesFrozenBrushes(int count, byte red, byte green, byte blue) =>
        StaDispatcher.RunAsync(_ =>
        {
            var converter = new CountToColorConverter();
            var first = converter.Convert([count, 10], typeof(Brush), null!, CultureInfo.InvariantCulture);
            var second = converter.Convert([count, 10], typeof(Brush), null!, CultureInfo.InvariantCulture);
            var brush = Assert.IsType<SolidColorBrush>(first);
            Assert.Same(first, second);
            Assert.True(brush.IsFrozen);
            Assert.Equal(Color.FromRgb(red, green, blue), brush.Color);
            converter.BaseColor = Colors.Pink;
            var background = Assert.IsType<SolidColorBrush>(
                converter.Convert([0, 10], typeof(Brush), null!, CultureInfo.InvariantCulture));
            Assert.Equal(Colors.Pink, background.Color);
            Assert.True(background.IsFrozen);
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(20)]
    public Task TrainingKeyboard_ReusesFrozenPalette(int count) => StaDispatcher.RunAsync(_ =>
    {
        var converter = new TrainingKeyBrushConverter();
        var values = new object[] { "A", new Dictionary<string, int> { ["A"] = count }, "", false };
        var first = converter.Convert(values, typeof(Brush), null!, CultureInfo.InvariantCulture);
        Assert.Same(first, converter.Convert(values, typeof(Brush), null!, CultureInfo.InvariantCulture));
        Assert.True(Assert.IsType<SolidColorBrush>(first).IsFrozen);
        var correct = converter.Convert(["A", values[1], "A", false], typeof(Brush), null!, CultureInfo.InvariantCulture);
        var error = converter.Convert(["A", values[1], "A", true], typeof(Brush), null!, CultureInfo.InvariantCulture);
        Assert.Equal(Color.FromRgb(0x48, 0xBB, 0x78), Assert.IsType<SolidColorBrush>(correct).Color);
        Assert.Equal(Color.FromRgb(0xF5, 0x65, 0x65), Assert.IsType<SolidColorBrush>(error).Color);
        return Task.CompletedTask;
    });
}
