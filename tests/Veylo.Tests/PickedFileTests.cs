using AwAUI.Headless;
using AwAUI.Platform;
using Veylo.Text;
using Veylo.Views;

namespace Veylo.Tests;

/// <summary>Choosing files, which attachments, Sends, keys, pictures and certificates share.</summary>
public sealed class PickedFileTests
{
    readonly HeadlessStorageProvider _files = new();

    [Fact]
    public async Task A_file_is_read_up_to_the_limit_and_no_further()
    {
        _files.EnqueueOpenFile(new HeadlessStorageFile("fits.txt", "12345"));
        var fits = Assert.IsType<PickedFile.Read>(await PickedFile.OneAsync(_files, "Choose", 5));
        Assert.Equal("12345"u8.ToArray(), fits.Contents);

        _files.EnqueueOpenFile(new HeadlessStorageFile("large.txt", "123456"));
        Assert.Equal(new PickedFile.TooLarge("large.txt"), await PickedFile.OneAsync(_files, "Choose", 5));
    }

    [Fact]
    public async Task Several_files_come_in_order_and_a_bad_one_does_not_stop_the_rest()
    {
        _files.EnqueueOpenFiles(new HeadlessStorageFile("a.txt", "1"), new HeadlessStorageFile("b.txt", "123456"),
            new HeadlessStorageFile("c.txt", "3"));
        List<string> told = [];

        await foreach (var file in PickedFile.SomeAsync(_files, "Choose", 5))
        {
            file.Give(new EnglishText(), (name, contents) => told.Add($"{name}: {contents.Length}"), told.Add);
        }

        Assert.Equal(["a.txt: 1", "“b.txt” is larger than 500 MB.", "c.txt: 1"], told);
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_named()
    {
        string? told = null;

        new PickedFile.Unreadable("locked.txt").Give(new EnglishText(), (_, _) => Assert.Fail("There is no file."), problem => told = problem);

        Assert.Equal("“locked.txt” couldn't be read.", told);
    }
}
