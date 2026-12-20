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
            // Instalado ou atualizado: o Word passa a achar o Hexa Draw (clique duplo nos desenhos).
            .OnAfterInstallFastCallback(_ => { try { Services.Ole.OleRegistration.Register(); } catch { } })
            .OnAfterUpdateFastCallback(_ => { try { Services.Ole.OleRegistration.Register(); } catch { } })
            // Desinstalado: tira o registro e devolve ao ChemDraw os desenhos dele.
            .OnBeforeUninstallFastCallback(_ =>
            {
                try { if (Services.Ole.OleRegistration.ChemDrawCompatibility) Services.Ole.OleRegistration.SetChemDrawCompatibility(false); } catch { }
                try { Services.Ole.OleRegistration.Unregister(); } catch { }
            })
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
