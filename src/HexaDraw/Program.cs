using Velopack;

namespace HexaDraw;

/// <summary>
/// Ponto de entrada. O Velopack (instalador e atualização) precisa rodar antes de qualquer janela: na instalação, na
/// atualização e na desinstalação ele chama o programa com argumentos próprios, faz o trabalho abaixo e sai na hora.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build()
            // Instalado ou atualizado: Word e PowerPoint, a entrada em Aplicativos do Windows e o atalho de desinstalar.
            .OnAfterInstallFastCallback(_ => AfterInstall())
            .OnAfterUpdateFastCallback(_ => AfterInstall())
            // Desinstalado: tira o registro e devolve os objetos CDX ao programa de origem.
            .OnBeforeUninstallFastCallback(_ =>
            {
                try { if (Services.Ole.OleRegistration.CdxCompatibility) Services.Ole.OleRegistration.SetCdxCompatibility(false); } catch { }
                try { Services.Ole.OleRegistration.Unregister(); } catch { }
                try { Services.FileTypes.Unregister(); } catch { }
            })
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    private static void AfterInstall()
    {
        try { Infrastructure.Settings.Load(); Infrastructure.L.Init(Infrastructure.Settings.Current.Language); } catch { }
        Services.InstallTasks.RunAllQuiet();
    }
}
