namespace Veylo.Views;

/// <summary>Where the owl beside the sign-in form looks.</summary>
public enum OwlLook
{
    Ahead,

    /// <summary>To the form, while something in it has the focus.</summary>
    Form,

    /// <summary>Nowhere: a hidden password is typed.</summary>
    Away,

    /// <summary>At a password that is shown.</summary>
    Password,
}
