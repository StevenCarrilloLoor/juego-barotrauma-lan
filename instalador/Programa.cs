using System;
using System.Windows.Forms;

namespace BaroLan.Instalador;

internal static class Programa
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Ordenes.Atender(args) is int salida) { return salida; }
        // Aqui va la ventana (Ventana.cs).
        MessageBox.Show("ventana pendiente", Motor.NombreMod);
        return 0;
    }
}
