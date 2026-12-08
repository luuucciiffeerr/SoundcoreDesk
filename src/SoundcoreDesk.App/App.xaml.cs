using System.IO;
using System.Text;
using System.Windows;
using Application = System.Windows.Application;

namespace SoundcoreDesk.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            Log(args.Exception);
            System.Windows.MessageBox.Show(
                args.Exception.GetBaseException().Message,
                "SoundcoreDesk",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log(args.ExceptionObject as Exception);
    }

    private static void Log(Exception? exception)
    {
        if (exception is null)
        {
            return;
        }

        try
        {
            var folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SoundcoreDesk");
            Directory.CreateDirectory(folder);

            var builder = new StringBuilder();
            builder.AppendLine(DateTime.Now.ToString("O"));
            for (var current = exception; current is not null; current = current.InnerException)
            {
                builder.AppendLine(current.GetType().FullName + ": " + current.Message);
                builder.AppendLine(current.StackTrace ?? "");
                builder.AppendLine();
            }

            File.AppendAllText(Path.Combine(folder, "crash.log"), builder.ToString());
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
