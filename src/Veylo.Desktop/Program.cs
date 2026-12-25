using AwAUI;
using AwAUI.Desktop;
using Veylo;

return AwAppBuilder.Create()
    .Run<MainPage>(args, window =>
    {
        window.Title = "Veylo";
        window.Size = new Size(1240, 820);
    });
