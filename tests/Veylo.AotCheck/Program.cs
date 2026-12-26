using System.Runtime.CompilerServices;
using Veylo.Services;
using Veylo.Tests;

const string Link = "otpauth://totp/Example:alex%40example.com?secret=JBSWY3DPEHPK3PXP&issuer=Example";
const int Width = 1920, Height = 1080;

var screen = QrPictures.White(Width, Height);
QrPictures.Draw(screen, Width, QrPictures.WebAddress, 200, 150, 5);
QrPictures.Draw(screen, Width, QrPictures.TwoStep, 1300, 600, 4, lightOnDark: true);

var failed = 0;
Check("runs as Native AOT", !RuntimeFeature.IsDynamicCodeSupported);
Check("dark code on white", Read(QrPictures.TwoStep) == new QrResult.Link(Link));
Check("light code on black", Read(QrPictures.TwoStep, lightOnDark: true) == new QrResult.Link(Link));
Check("two codes on a screen", QrScanner.Payloads(screen, Width, Height).Count == 2);
Check("the right one of two", QrScanner.Read(screen, Width, Height) == new QrResult.Link(Link));
Check("a web address", Read(QrPictures.WebAddress) == new QrResult.NotTwoStep());
Check("an export", Read(QrPictures.Migration) == new QrResult.Migration());
Check("no code", QrScanner.Read(QrPictures.White(300, 300), 300, 300) == new QrResult.NoCode());
return failed;

static QrResult Read(string[] code, bool lightOnDark = false)
{
    var (rgba, size) = QrPictures.Of(code, lightOnDark: lightOnDark);
    return QrScanner.Read(rgba, size, size);
}

void Check(string what, bool passed)
{
    Console.WriteLine($"{(passed ? "ok    " : "FAILED")} {what}");
    if (!passed) failed++;
}
