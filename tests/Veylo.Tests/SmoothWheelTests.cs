using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.Services;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.Views;

namespace Veylo.Tests;

public sealed class SmoothWheelTests
{
    static readonly TimeSpan Frame = TimeSpan.FromSeconds(1 / 60.0);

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

    [Fact]
    public void A_fine_turn_is_spread_over_many_frames()
    {
        var glide = new Glide(0) { Target = 43 };
        var (last, longest, frames) = (0.0, 0.0, 0);
        while (!glide.Done)
        {
            glide.Advance(Frame);
            Assert.InRange(glide.Position, last, 43);
            (longest, last) = (Math.Max(longest, glide.Position - last), glide.Position);
            frames++;
        }

        // AwAUI alone takes the 43 points in one frame.
        Assert.InRange(longest, 1, 10);
        Assert.InRange(frames, 8, 20);
    }

    [Fact]
    public void Steady_turns_move_evenly_and_the_length_of_a_frame_does_not_matter()
    {
        var (glide, fine) = (new Glide(0), new Glide(0));
        List<double> steps = [];
        for (var frame = 0; frame < 40; frame++)
        {
            // 40 points in every second frame.
            if (frame % 2 == 0)
            {
                glide.Target += 40;
                fine.Target += 40;
            }

            var before = glide.Position;
            glide.Advance(Frame);
            fine.Advance(Frame / 2);
            fine.Advance(Frame / 2);
            Assert.Equal(glide.Position, fine.Position, 0.001);
            steps.Add(glide.Position - before);
        }

        Assert.All(steps.Skip(20), step => Assert.InRange(step, 15, 25));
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
