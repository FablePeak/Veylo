using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;

namespace Veylo.Tests;

public sealed class WheelTests
{
    static PageHost Open(bool motion = true)
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [new SampleVaultSource(new ManualTime())],
            Time = new ManualTime(),
            Clipboard = new FakeClipboard(),
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US"),
        });
        app.Start();
        return new PageHost(app, motion: motion);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fine_turn_glides_unless_there_should_be_less_motion(bool motion)
    {
        var page = Open(motion);
        var (form, at) = Form(page);
        var clock = new ManualUIClock();
        page.Host.Root.Clock = clock;
        List<double> steps = [];

        // As from a wheel with a high resolution, or over a remote connection.
        page.Window.TrackpadScroll(at, 43, 0, ScrollPhase.None);
        for (var frame = 0; frame < 30; frame++)
        {
            var before = form.ScrollController!.OffsetY;
            clock.Advance(TimeSpan.FromSeconds(1 / 60.0));
            page.Platform.RunFrame();
            steps.Add(form.ScrollController.OffsetY - before);
        }

        Assert.Equal(43, form.ScrollController!.OffsetY, 0.01);
        Assert.All(steps, step => Assert.True(step >= 0));
        if (motion) Assert.InRange(steps.Max(), 1, 12);
        else Assert.InRange(steps.Max(), 20, 43);
    }

    [Fact]
    public void Less_motion_chosen_later_counts_at_once()
    {
        var page = Open();
        Assert.NotNull(page.Host.Pipeline.PreciseWheelAnimation);

        page.Platform.ReducedMotionPreference.PrefersReducedMotion = true;
        page.Settle();
        Assert.Null(page.Host.Pipeline.PreciseWheelAnimation);
        Assert.Null(page.Host.Pipeline.WheelAnimation);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_turn_of_the_wheel_goes_as_far_as_before(bool motion)
    {
        var page = Open(motion);
        var (form, at) = Form(page);

        page.Window.WheelNotches(at, 1);
        page.Wait(TimeSpan.FromMilliseconds(500));
        Assert.Equal(100, form.ScrollController!.OffsetY, 0.01);

        foreach (var _ in Enumerable.Range(0, 3)) page.Window.WheelNotches(at, 0.25f);
        page.Wait(TimeSpan.FromMilliseconds(500));
        Assert.Equal(175, form.ScrollController.OffsetY, 0.01);

        page.Window.WheelNotches(at, -1);
        page.Wait(TimeSpan.FromMilliseconds(500));
        Assert.Equal(75, form.ScrollController.OffsetY, 0.01);

        page.Window.WheelNotches(at, 50);
        page.Wait(TimeSpan.FromMilliseconds(600));
        Assert.Equal(form.ScrollController.MaxOffset.Y, form.ScrollController.OffsetY, 0.01);
    }

    [Fact]
    public void A_place_chosen_on_the_way_is_kept()
    {
        var page = Open();
        var (form, at) = Form(page);
        page.Window.WheelNotches(at, 3);
        page.Settle();

        form.ScrollController!.JumpTo(0, 40);
        page.Wait(TimeSpan.FromMilliseconds(500));

        Assert.Equal(40, form.ScrollController.OffsetY, 0.01);
    }

    [Fact]
    public void Going_on_in_another_place_finishes_both()
    {
        var page = Open();
        page.Select(page.RowNames()[0]);
        var grid = page.All().First(e => e.HasClass("aw-datagrid"));
        page.Window.WheelNotches(Middle(grid), 2);
        page.Settle();
        var (form, at) = Form(page);
        page.Window.WheelNotches(at, 1);
        page.Wait(TimeSpan.FromMilliseconds(600));

        Assert.Equal(200, grid.ScrollController!.OffsetY, 0.01);
        Assert.Equal(100, form.ScrollController!.OffsetY, 0.01);
    }

    static (Element Form, Point At) Form(PageHost page)
    {
        page.Choose("new-item", "Driver's license");
        page.Wait(TimeSpan.FromMilliseconds(400));
        var form = page.All().First(e => e.HasClass("editor-body"));
        form.ScrollController!.JumpTo(0, 0);
        page.Settle();
        return (form, Middle(form));
    }

    static Point Middle(Element element)
    {
        var box = element.GetBoundingClientRect();
        return new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
    }
}
