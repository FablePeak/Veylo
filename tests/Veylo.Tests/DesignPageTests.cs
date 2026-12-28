using AwAUI;
using AwAUI.Platform;
using AwAUI.UI;
using Veylo.State;
using Veylo.Vault;
using Veylo.Vault.Tests;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>The sidebar with its numbers, the tiles, copying by a click on a value, and how a dialog closes.</summary>
public sealed class DesignPageTests : IDisposable
{
    readonly FakeVaultSource _source = new() { Folders = [new Grouping("w", "Work") { AccountId = "one" }, new Grouping("s", "Work/Servers") { AccountId = "one" }] };
    readonly ManualTime _time = new();
    readonly FakeClipboard _clipboard = new();
    PageHost? _page;

    public void Dispose() => _page?.Dispose();

    PageHost Open(bool motion = false, string culture = "en-US")
    {
        var app = new AppModel(new AppServices
        {
            DemoSources = [_source],
            Time = _time,
            Clipboard = _clipboard,
            SystemCulture = System.Globalization.CultureInfo.GetCultureInfo(culture),
        });
        app.Start();
        return _page = new PageHost(app, motion: motion);
    }

    void Login(string name, string? folder = null, bool favorite = false) => _source.Add(new VaultItem
    {
        Id = name.ToLowerInvariant(),
        AccountId = _source.Account.Id,
        Kind = ItemKind.Login,
        Name = name,
        Username = "someone@example.com",
        Password = "made-up-" + name,
        FolderId = folder is null ? null : folder == "Work" ? "w" : "s",
        FolderName = folder,
        Favorite = favorite,
    });

    internal static void Unfold(PageHost page, string folder) =>
        page.Click(PageHost.Descendants(page.Entry(folder)).First(e => e.GetAttribute("part") == "indicator"));

    [Fact]
    public void The_sidebar_counts_the_items_and_keeps_the_tools_above_the_folders()
    {
        Login("Mail", "Work", favorite: true);
        Login("Build", "Work/Servers");
        Login("Shop");
        var page = Open();
        Unfold(page, "Work");

        var entries = page.Entries();
        Assert.Equal("All items 3", entries[0]);
        Assert.Equal("Favorites 1", entries[1]);
        Assert.Contains("Logins 3", entries);
        Assert.Contains("Cards", entries);
        Assert.Contains("Work 2", entries);
        Assert.Contains("Servers 1", entries);
        Assert.True(Array.IndexOf(entries, "Watchtower") < Array.IndexOf(entries, "Folders"));
        Assert.Equal("Trash", entries[^1]);
    }

    [Theory]
    [InlineData("en-US", "Favorites", true)]
    [InlineData("vi-VN", "Yêu thích", true)]
    [InlineData("vi-VN", "Yêu thích", false)]
    public void One_click_switches_from_a_folder_to_favorites_even_when_the_rows_are_identical(
        string culture, string favorites, bool motion)
    {
        const string folder = "Veylo QA A19C";
        const string note = "Veylo QA 7D56-A19C";
        _source.Folders = [new Grouping("qa", folder) { AccountId = _source.Account.Id }];
        for (var i = 0; i < 285; i++) Login($"Account {i}");
        _source.Add(new VaultItem
        {
            Id = "note", AccountId = _source.Account.Id, Kind = ItemKind.Note,
            Name = note, FolderId = "qa", FolderName = folder, Favorite = true,
            Archived = DateTimeOffset.UnixEpoch,
        });
        var page = Open(motion, culture);
        page.Click(page.Entry(page.App.Text.Archive));
        page.Select(note);
        page.Choose("more-actions", page.App.Text.Unarchive);
        Assert.Empty(page.RowNames());
        Assert.False(page.Has("record-name"));

        for (var i = 0; i < 6; i++)
        {
            page.Click(page.Entry(folder), KeyModifiers.None);
            Assert.Equal(folder, page.ById("list-title").TextContent);
            Assert.True(page.Has("delete-folder"));
            Assert.Equal([note], page.RowNames());
            if (i == 2) page.Select(note);

            if (i == 1)
            {
                var label = PageHost.Descendants(page.Entry(folder)).First(e => e.HasClass("sidebar-name"));
                var bounds = label.GetBoundingClientRect();
                page.Pointer(RawPointerEventType.Move, new Point(bounds.X + 8, bounds.Y + 8), PointerButtons.None, PointerButtons.None);
                page.WaitFor(() => page.All().Any(e => e.HasClass("aw-tooltip") && e.TextContent == folder));
            }

            var entry = page.Entry(favorites);
            var target = (i / 2) switch
            {
                0 => entry,
                1 => PageHost.Descendants(entry).First(e => e.HasClass("sidebar-name")),
                _ => PageHost.Descendants(entry).First(e => e.HasClass("sidebar-count")),
            };
            var box = target.GetBoundingClientRect();
            var at = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
            page.Pointer(RawPointerEventType.Move, at, PointerButtons.None, PointerButtons.None);
            page.Pointer(RawPointerEventType.Down, at, PointerButtons.Left, PointerButtons.Left);
            if (i % 2 == 1)
            {
                _source.Entries[^1] = _source.Entries[^1] with { };
                _source.Change();
                page.Settle();
            }
            page.Pointer(RawPointerEventType.Up, at, PointerButtons.Left, PointerButtons.None);

            Assert.Equal(favorites, page.ById("list-title").TextContent);
            Assert.False(page.Has("delete-folder"));
            Assert.Equal([note], page.RowNames());
            if (i >= 2) Assert.Equal(note, page.ById("record-name").TextContent);
        }
    }

    [Fact]
    public void The_numbers_follow_the_vault()
    {
        Login("Mail");
        var page = Open();
        Assert.Contains("Logins 1", page.Entries());

        Login("Shop");
        _source.Change();
        page.Settle();

        Assert.Contains("Logins 2", page.Entries());
    }

    [Fact]
    public void The_list_names_what_it_shows_and_a_folder_by_its_last_part()
    {
        Login("Build", "Work/Servers");
        var page = Open();
        Assert.Equal("All items", page.ById("list-title").TextContent);
        var cell = Assert.Single(page.All(), e => e.HasClass("folder-cell"));
        Assert.Equal("Servers", cell.TextContent.Trim());

        Unfold(page, "Work");
        page.Click(page.Entry("Servers"));

        Assert.Equal("Servers", page.ById("list-title").TextContent);
        Assert.Equal("Work /", page.ById("list-path").TextContent);
        Assert.True(page.Has("rename-folder"));
    }

    [Fact]
    public void A_click_on_a_value_copies_it_and_its_button_shows_a_check_mark_for_a_while()
    {
        Login("Mail");
        var page = Open();
        page.Select("Mail");
        var button = page.All().First(e => e.Tag == "button" && e.GetAttribute("aria-label") == "Copy User name");
        Assert.Equal(Veylo.Views.Icons.Document(IconName.Copy, false), Icon(button));

        page.Click(page.All().First(e => e.HasClass("field-body") && e.TextContent.Contains("someone@example.com", StringComparison.Ordinal)));

        Assert.Equal("someone@example.com", _clipboard.Text);
        button = page.All().First(e => e.Tag == "button" && e.GetAttribute("aria-label") == "Copy User name");
        Assert.Equal(Veylo.Views.Icons.Document(IconName.Check, false), Icon(button));

        _time.Advance(TimeSpan.FromSeconds(10));
        page.Settle();
        button = page.All().First(e => e.Tag == "button" && e.GetAttribute("aria-label") == "Copy User name");
        Assert.Equal(Veylo.Views.Icons.Document(IconName.Copy, false), Icon(button));

        static object? Icon(Element of) => PageHost.Descendants(of).OfType<SvgElement>().First().Document;
    }

    [Theory]
    [InlineData("code-value")]
    [InlineData("code-names")]
    public void A_click_on_a_code_or_its_name_copies_the_code(string target)
    {
        _source.Add(new VaultItem
        {
            Id = "mail",
            AccountId = _source.Account.Id,
            Kind = ItemKind.Login,
            Name = "Mail",
            Totp = Veylo.Crypto.Totp.Parse("JBSWY3DPEHPK3PXP"),
        });
        var page = Open();
        page.Click(page.Entry("One-time codes"));

        page.Click(page.All().Single(e => e.HasClass(target)));

        var shown = page.All().Single(e => e.HasClass("code-value")).TextContent;
        Assert.Equal(shown.Replace(" ", "", StringComparison.Ordinal), _clipboard.Text);
    }

    [Fact]
    public void Switching_sidebar_entries_shows_the_new_panel_immediately()
    {
        Login("Mail");
        var page = Open(motion: true);
        page.Wait(TimeSpan.FromMilliseconds(300));

        foreach (var entry in new[] { "Logins", "Cards", "One-time codes", "Generator", "All items" })
        {
            page.Click(page.Entry(entry));
            var columns = page.All().Single(e => e.HasClass("columns"));
            var panel = PageHost.Descendants(columns).First(e => e.HasClass("panel"));
            var box = panel.GetBoundingClientRect();
            // The panel's top padding should already have its final colour on the first frame.
            Color Background() => page.Window.Framebuffer!.GetPixel((int)box.X + 24, (int)box.Y + 4);
            var first = Background();
            page.Wait(TimeSpan.FromMilliseconds(300));
            Assert.Equal(Background(), first);
        }
    }

    [Fact]
    public void The_sidebar_highlight_changes_gradually_unless_motion_is_reduced()
    {
        var page = Open(motion: true);
        page.Wait(TimeSpan.FromMilliseconds(300));
        var box = page.Entry("Cards").GetBoundingClientRect();
        Color Highlight() => page.Window.Framebuffer!.GetPixel((int)box.X + 6, (int)(box.Y + box.Height / 2));

        var idle = Highlight();
        page.Click(page.Entry("Cards"));
        page.Wait(TimeSpan.FromMilliseconds(32));
        var changing = Highlight();
        page.Wait(TimeSpan.FromMilliseconds(200));
        var selected = Highlight();
        Assert.NotEqual(idle, changing);
        Assert.NotEqual(selected, changing);

        page.Platform.ReducedMotionPreference.PrefersReducedMotion = true;
        page.Settle();
        page.Click(page.Entry("Logins"));
        Assert.Equal(idle, Highlight());
    }

    [Fact]
    public void A_dialog_that_closes_fades_out_of_reach_and_is_then_gone()
    {
        Login("Mail");
        var page = Open(motion: true);
        page.Click("new-folder");
        page.Wait(TimeSpan.FromMilliseconds(400));
        Assert.Contains(page.All(), e => e.Role == Role.Dialog);

        page.Window.TypeKey(PhysicalKey.Escape, KeyModifiers.None);
        page.Settle();
        var leaving = Assert.Single(page.All(), e => e.HasClass("leaving"));
        Assert.Contains(PageHost.Descendants(leaving), e => e.Role == Role.Dialog);
        Assert.Equal("true", leaving.GetAttribute("aria-hidden"));
        Assert.True(leaving.IsInert);

        page.Wait(TimeSpan.FromMilliseconds(400));
        Assert.DoesNotContain(page.All(), e => e.Role == Role.Dialog || e.HasClass("leaving"));
    }

    [Fact]
    public void With_less_motion_a_dialog_is_gone_at_once()
    {
        Login("Mail");
        var page = Open();
        page.Click("new-folder");
        Assert.Contains(page.All(), e => e.Role == Role.Dialog);

        page.Window.TypeKey(PhysicalKey.Escape, KeyModifiers.None);
        page.Settle();

        Assert.DoesNotContain(page.All(), e => e.Role == Role.Dialog || e.HasClass("leaving"));
    }

    [Theory]
    [InlineData("mail", "M")]
    [InlineData("  (shop)", "S")]
    [InlineData("đan", "Đ")]
    [InlineData("a\u0302n", "Â")]
    [InlineData("1st bank", "1")]
    [InlineData("…", null)]
    [InlineData("", null)]
    public void A_tile_has_the_first_letter_of_the_name(string name, string? letter) => Assert.Equal(letter, Tiles.Letter(name));

    [Fact]
    public void A_tile_keeps_its_colour_from_run_to_run()
    {
        // The hash of nothing is 2166136261, and that leaves 1 when divided by the five colours.
        Assert.Equal("tile tile-2", Tiles.Class(ItemKind.Login, "", false));
        Assert.Equal(Tiles.Class(ItemKind.Login, "Mail", true), Tiles.Class(ItemKind.Login, "Mail", false) + " large");
        Assert.Equal(5, Enumerable.Range(0, 100).Select(i => Tiles.Class(ItemKind.Login, "Entry " + i, false)).Distinct().Count());
    }

    static Element Named(PageHost page, string label) => page.All().Single(e => e.GetAttribute("aria-label") == label);

    // The buttons show under the pointer, as they do for a person who goes to the row first.
    static void PressInRow(PageHost page, string folder, string label)
    {
        var at = page.Entry(folder).GetBoundingClientRect();
        page.Pointer(RawPointerEventType.Move, new Point(at.X + 30, at.Y + 12), PointerButtons.None, PointerButtons.None);
        page.Settle();
        page.Click(Named(page, label));
    }

    [Fact]
    public void A_folder_row_makes_a_folder_inside_it_and_shows_it()
    {
        var page = Open();
        Assert.DoesNotContain(page.Entries(), entry => entry.StartsWith("Servers", StringComparison.Ordinal));

        PressInRow(page, "Work", "New folder in Work");
        page.Type("dialog-name", "Clients");
        page.Click("dialog-ok");

        Assert.Contains("create-folder Work/Clients", _source.Calls);
        Assert.Contains("Clients", page.Entries());
        // The button did not open the folder it is on.
        Assert.Equal("All items", page.All().Single(e => e.HasClass("list-title")).TextContent);
    }

    [Fact]
    public void A_folder_row_deletes_its_own_level_and_keeps_the_ones_below()
    {
        _source.Folders = [.. _source.Folders, new Grouping("d", "Work/Servers/Data") { AccountId = "one" }];
        var page = Open();
        Unfold(page, "Work");

        PressInRow(page, "Servers", "Delete folder: Servers");
        page.Click("dialog-ok");

        Assert.Equal(["Work", "Work/Data"], _source.Folders.Select(folder => folder.Name).Order());
    }

    [Fact]
    public void A_level_whose_folders_cannot_move_up_is_kept()
    {
        var page = Open();
        PressInRow(page, "Work", "Delete folder: Work");
        _source.WriteFailure = new HttpRequestException("offline");
        page.Click("dialog-ok");

        Assert.DoesNotContain("delete-folder w", _source.Calls);
        Assert.Equal(["Work", "Work/Servers"], _source.Folders.Select(folder => folder.Name).Order());
    }

    [Fact]
    public void Items_without_a_folder_have_no_folder_buttons()
    {
        var page = Open();
        Assert.DoesNotContain(PageHost.Descendants(page.Entry("No folder")), e => e.HasClass("icon-button"));
    }

    [Fact]
    public void The_head_of_the_list_makes_a_folder_inside_the_one_shown()
    {
        var page = Open();
        page.Click(page.Entry("Work"));
        page.Click("folder-inside");
        page.Type("dialog-name", "Clients");
        page.Click("dialog-ok");
        Assert.Contains("create-folder Work/Clients", _source.Calls);
    }

    [Fact]
    public void Deep_folders_keep_room_for_their_names()
    {
        const string path = "Company/Technical/Production/Databases/Backups/Cold storage/Tapes";
        _source.Folders = [new Grouping("t", path) { AccountId = "one" }];
        var page = Open();
        var names = path.Split('/');
        foreach (var folder in names[..^1]) Unfold(page, folder);

        var left = 0f;
        foreach (var folder in names)
        {
            var parts = PageHost.Descendants(page.Entry(folder)).ToList();
            var name = parts.First(e => e.HasClass("sidebar-name")).GetBoundingClientRect();
            Assert.True(name.X > left, folder + " does not step in");
            Assert.True(name.Width >= 60, folder + " has no room");
            left = name.X;
            // The name ends before the arrow.
            if (folder != names[^1]) Assert.True(name.Right <= parts.First(e => e.GetAttribute("part") == "indicator").GetBoundingClientRect().X, folder);
        }
    }

    [Theory]
    [InlineData("Customers and their long contracts", "Customers and their long contracts")]
    [InlineData("Work/Servers", "Work / Servers")]
    public void A_folder_name_that_may_be_cut_shows_whole_over_the_row(string path, string shown)
    {
        _source.Folders = [new Grouping("f", path) { AccountId = "one" }];
        var page = Open();
        if (path.Contains('/')) Unfold(page, "Work");
        var name = PageHost.Descendants(page.Entry(path[(path.LastIndexOf('/') + 1)..])).First(e => e.HasClass("sidebar-name"));
        var at = name.GetBoundingClientRect();
        page.Pointer(RawPointerEventType.Move, new Point(at.X + 8, at.Y + 8), PointerButtons.None, PointerButtons.None);

        page.WaitFor(() => page.All().Any(e => e.HasClass("aw-tooltip") && e.TextContent == shown));
    }

    [Fact]
    public void A_form_ends_in_line_with_its_buttons_whether_or_not_it_scrolls()
    {
        var page = Open();
        page.Choose("new-item", "Driver's license");
        Assert.Equal(Right("editor-save"), Right("editor-name"), 0.01);
        page.Click("editor-cancel");

        page.Click(page.Entry("Sends"));
        page.Click("new-send");
        Assert.Equal(Right("send-save"), Right("send-name"), 0.01);

        double Right(string id)
        {
            var element = page.ById(id);
            var box = (element.Tag == "input" ? element.Parent! : element).GetBoundingClientRect();
            return box.X + box.Width;
        }
    }

    [Fact]
    public void The_fields_of_a_form_stay_as_they_are_while_it_scrolls_under_the_pointer()
    {
        var page = Open(motion: true);
        page.Choose("new-item", "Driver's license");
        page.Wait(TimeSpan.FromMilliseconds(400));
        var form = page.All().First(e => e.HasClass("editor-body"));
        var box = form.GetBoundingClientRect();
        var middle = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        page.Pointer(RawPointerEventType.Move, middle, PointerButtons.None, PointerButtons.None);
        // One of them has the focus, and is written in meanwhile.
        page.All().Last(e => e.Tag == "input").Focus();
        page.Wait(TimeSpan.FromMilliseconds(300));
        form.ScrollController!.JumpTo(0, 0);
        page.Settle();
        var height = form.ScrollController.ContentSize.Height;
        var (edges, passed) = (new HashSet<Color>(), new HashSet<Element>());

        for (var step = 0; step < 24; step++)
        {
            if (step < 6) page.Window.WheelNotches(middle, 1);
            page.Window.TypeText("w");
            page.Wait(TimeSpan.FromMilliseconds(16));
            Assert.Equal(height, form.ScrollController.ContentSize.Height);
            foreach (var field in Fields())
            {
                var at = field.GetBoundingClientRect();
                if (at.Y < box.Y + 4 || at.Y + at.Height > box.Y + box.Height - 4) continue;
                edges.Add(page.Window.Framebuffer!.GetPixel((int)(at.X + at.Width / 2), (int)Math.Round(at.Y)));
                if (at.Y <= middle.Y && middle.Y <= at.Y + at.Height) passed.Add(field);
                var name = Before(field)!.GetBoundingClientRect();
                Assert.Equal(6, at.Y - (name.Y + name.Height), 0.01);
            }
        }

        Assert.True(form.ScrollController.OffsetY > 300);
        Assert.True(passed.Count > 1);
        Assert.Single(edges);

        // Those with a name above them, without the one in use.
        IEnumerable<Element> Fields() => page.All().Where(e => e.HasClass("aw-textbox")
            && Before(e)?.HasClass("label") == true && !PageHost.Descendants(e).Any(i => i.IsFocused));

        static Element? Before(Element field) => field.Parent!.Children.TakeWhile(e => e != field).LastOrDefault();
    }

    [Fact]
    public void A_picked_picture_is_shown_and_another_file_has_an_icon()
    {
        var page = Open();
        page.Choose("new-item", "Login");
        page.Platform.HeadlessStorageProvider.EnqueueOpenFiles(
            new AwAUI.Headless.HeadlessStorageFile("photo.bmp", Bmp(40, 20, _ => (255, 0, 0))),
            new AwAUI.Headless.HeadlessStorageFile("notes.txt", "made up"));
        page.Click("editor-add-files");
        page.WaitFor(() => Tiles().Any(tile => PageHost.Descendants(tile).Any(e => e is ImageElement)));

        var tiles = Tiles();
        Assert.Equal(2, tiles.Length);
        Assert.DoesNotContain(PageHost.Descendants(tiles[1]), e => e is ImageElement);
        Assert.Contains(PageHost.Descendants(tiles[1]), e => e.HasClass("app-icon"));

        Element[] Tiles() => [.. page.All().Where(e => e.HasClass("tile") && e.HasClass("file"))];
    }

    [Fact]
    public void The_tray_uses_the_embedded_owl_with_transparent_corners()
    {
        using var icon = Tray.TrayPicture.Make();
        Assert.Equal((32, 32), (icon.Width, icon.Height));
        var pixels = icon.ToRgbaUnpremultiplied();
        Assert.Equal(0, pixels[3]);
        var forehead = (10 * icon.Width + 16) * 4;
        Assert.Equal([233, 86, 57, 255], pixels[forehead..(forehead + 4)]);
    }

    [Fact]
    public async Task Preview_decoding_releases_its_slot_even_when_the_first_window_stops_pumping()
    {
        var bytes = Bmp(12, 12, _ => (10, 20, 30));
        var previous = SynchronizationContext.Current;
        Task<AwAUI.Graphics.Bitmap?> first;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new PageHost.Queue());
            first = Thumbnails.MakeAsync(bytes, 8, CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        using var picture = await first;
        Assert.NotNull(picture);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Thumbnails.MakeAsync(bytes, 8, new CancellationToken(true)));
        using var next = await Thumbnails.MakeAsync(bytes, 8, CancellationToken.None);
        Assert.NotNull(next);
    }

    [Fact]
    public void A_picked_picture_shows_small_and_square()
    {
        // 40 by 20: red on the left, blue on the right, with green at both outer ends, which the square leaves out.
        using var small = Thumbnails.Make(Bmp(40, 20, x => x is < 10 or >= 30 ? (0, 255, 0) : x < 20 ? (255, 0, 0) : (0, 0, 255)), 8);

        Assert.NotNull(small);
        Assert.Equal((8, 8), (small.Width, small.Height));
        var pixels = small.ToRgbaUnpremultiplied();
        Assert.Equal([255, 0, 0, 255], pixels[..4]);
        Assert.Equal([0, 0, 255, 255], pixels[(7 * 4)..(8 * 4)]);
    }

    [Fact]
    public void A_picture_above_the_preview_budget_uses_the_file_icon()
    {
        var bytes = Bmp(2048, 2049, _ => (0, 0, 0));
        Assert.Null(Thumbnails.Make(bytes, 8));
    }

    [Fact]
    public void A_file_that_is_no_picture_has_no_small_one()
    {
        Assert.Null(Thumbnails.Make([1, 2, 3], 8));
        Assert.Null(Thumbnails.Make([], 8));
        // The beginning of a PNG file and nothing after it.
        Assert.Null(Thumbnails.Make([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0], 8));
    }

    internal static byte[] Bmp(int width, int height, Func<int, (int Red, int Green, int Blue)> color)
    {
        var stride = (width * 3 + 3) / 4 * 4;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("BM"u8);
        writer.Write(54 + stride * height);
        writer.Write(0);
        writer.Write(54);
        writer.Write(40);
        writer.Write(width);
        writer.Write(height);
        writer.Write((short)1);
        writer.Write((short)24);
        for (var i = 0; i < 6; i++) writer.Write(0);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (red, green, blue) = color(x);
                writer.Write((byte)blue);
                writer.Write((byte)green);
                writer.Write((byte)red);
            }

            writer.Write(new byte[stride - width * 3]);
        }

        return stream.ToArray();
    }
}
