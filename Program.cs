namespace MyZip;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 1 && args[0].Equals("--register-shell", StringComparison.OrdinalIgnoreCase))
        {
            ExplorerIntegration.Register();
            return;
        }
        if (args.Length == 1 && args[0].Equals("--unregister-shell", StringComparison.OrdinalIgnoreCase))
        {
            ExplorerIntegration.Unregister();
            return;
        }
        // To customize application configuration such as set high DPI settings or default font,
        // see https://aka.ms/applicationconfiguration.
        ApplicationConfiguration.Initialize();
        Application.Run(new Form1(args));
    }    
}
