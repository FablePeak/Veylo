using System.Reflection;
using Veylo.Text;
using Veylo.Vault;

namespace Veylo.Tests;

public sealed class TextTests
{
    public static TheoryData<string> Languages => ["en", "vi"];

    static AppText Of(string language) => language == "vi" ? new VietnameseText() : new EnglishText();

    [Theory]
    [MemberData(nameof(Languages))]
    public void No_text_is_empty(string language)
    {
        var text = Of(language);
        var empty = typeof(AppText).GetProperties()
            .Where(property => property.PropertyType == typeof(string))
            .Where(property => string.IsNullOrWhiteSpace((string?)property.GetValue(text)))
            .Select(property => property.Name)
            .ToList();
        var methods = typeof(AppText).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.ReturnType == typeof(string) && !method.IsSpecialName);
        foreach (var method in methods)
        {
            var arguments = method.GetParameters()
                .Select(parameter => parameter.ParameterType == typeof(string) ? "x"
                    : parameter.ParameterType == typeof(int) ? (object)2
                    : null)
                .ToArray();
            if (arguments.Contains(null)) continue;
            if (string.IsNullOrWhiteSpace((string?)method.Invoke(text, arguments))) empty.Add(method.Name);
        }

        Assert.Empty(empty);
        Assert.All(Enum.GetValues<FieldLabel>(), label => Assert.NotEmpty(text.Label(label)));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_document_property_has_a_label(string language)
    {
        var text = Of(language);
        var keys = new[] { CipherKind.BankAccount, CipherKind.DriversLicense, CipherKind.Passport }
            .SelectMany(kind => DocumentField.For(kind))
            .Select(field => field.Key);

        Assert.All(keys, key => Assert.NotEqual(key, text.DocumentField(key)));
    }

    /// <summary>Upstream <c>APIErrorLocalizedDescriptionTests</c>: an error reads as a sentence, never as a type name.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_request_error_reads_as_a_sentence(string language)
    {
        var text = Of(language);
        ApiError[] errors =
        [
            new ApiError.InvalidServerUrl(), new ApiError.Http(401, null), new ApiError.Http(-1, null),
            new ApiError.TwoFactorRequired(["0"]), new ApiError.NewDeviceVerificationRequired(),
            new ApiError.CaptchaRequired(), new ApiError.InvalidClientVersion(),
            new ApiError.AccountVerificationFailed(), new ApiError.UnsupportedKdf(9), new ApiError.MissingUserKey(),
            new ApiError.InsecureServerUrl(), new ApiError.UnexpectedResponse(502, "x"), new ApiError.SsoRejected(null),
            new ApiError.SsoStateMismatch(), new ApiError.NoMasterPassword(), new ApiError.WrongMasterPassword(),
        ];

        Assert.All(errors, error =>
        {
            var message = text.Error(error);
            Assert.EndsWith(".", message);
            Assert.DoesNotContain("ApiError", message);
        });
    }

    [Fact]
    public void A_server_message_is_shown_as_sent()
    {
        var text = new EnglishText();

        Assert.Equal("Server error (400): Slow down", text.Error(new ApiError.Http(400, " Slow down ")));
        Assert.Equal("No route", text.Error(new ApiError.Http(-1, "No route")));
    }

    [Fact]
    public void English_counts_one_item_in_the_singular()
    {
        var text = new EnglishText();

        Assert.Equal("1 of 1 item", text.ItemCount(1, 1));
        Assert.Equal("2 of 1,000 items", text.ItemCount(2, 1_000));
        Assert.Equal("1 item can't be shown", text.HiddenItems(1));
    }
}
