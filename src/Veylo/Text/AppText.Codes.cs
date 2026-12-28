using Veylo.Vault;

namespace Veylo.Text;

/// <summary>The import of a Google Authenticator export.</summary>
public abstract partial class AppText
{
    public abstract string CodeImportTitle { get; }
    public abstract string CodeImportSteps { get; }
    public abstract string CodeImportPictures { get; }
    public abstract string FromImageFiles { get; }
    public abstract string ExportCodesRead(int read, int expected);
    public abstract string ExportCodesMissing { get; }
    public abstract string DamagedExportCode { get; }
    public abstract string ExportCodeReadAlready { get; }
    public abstract string NotAnExportCode { get; }
    public abstract string CodeImportChoose { get; }
    public abstract string CodeGoesTo(string name);
    public abstract string AsNewLogin { get; }
    public abstract string DoNotImport { get; }
    public abstract string CodesAlreadyHeld(int count);
    public abstract string NoCodesToImport { get; }
    public abstract string UnsupportedCode(UnsupportedAccount account);
    public abstract string CodeTargetsChanged { get; }
    public abstract string ImportCodes(int count);
    public abstract string ImportedCodes(int attached, int created);
    public abstract string DeleteCodePictures { get; }
}
