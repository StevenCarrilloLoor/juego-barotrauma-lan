using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace BarotraumaLAN;

public enum PermisoDeRed
{
    /// <summary>No hay regla: Windows preguntara al abrir la partida.</summary>
    SinRegla,
    /// <summary>Bloqueado en los dos tipos de red: nadie de fuera podra entrar.</summary>
    Bloqueado,
    /// <summary>Permitido solo en un tipo de red (privada o publica).</summary>
    SoloEnParte,
    Permitido
}

/// <summary>
/// Mira (solo lee, nunca cambia) si el cortafuegos de Windows deja llegar a los demas hasta un programa. Es la causa mas
/// corriente de «creo la partida y nadie puede entrar», y el juego no la cuenta.
/// </summary>
public static class Cortafuegos
{
    private const string Clave = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules";

    /// <summary>Null si no se puede saber.</summary>
    public static PermisoDeRed? Mirar(string programa)
    {
        if (!OperatingSystem.IsWindows()) { return null; }
        try
        {
            using RegistryKey? k = Registry.LocalMachine.OpenSubKey(Clave);
            if (k is null) { return null; }
            var reglas = new List<string>();
            foreach (string nombre in k.GetValueNames()) { reglas.Add(k.GetValue(nombre) as string ?? ""); }
            return Evaluar(reglas, programa);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>Reglas tal como las guarda Windows: «v2.32|Action=Allow|Active=TRUE|Dir=In|Protocol=17|Profile=Public|App=C:\...|».</summary>
    public static PermisoDeRed Evaluar(IEnumerable<string> reglas, string programa)
    {
        string buscado = Path.GetFullPath(programa);
        bool privada = false, publica = false, privadaNo = false, publicaNo = false;
        foreach (string regla in reglas)
        {
            // Descarte rapido: hay mas de mil reglas y casi ninguna es de este programa.
            if (!regla.Contains(Path.GetFileName(buscado), StringComparison.OrdinalIgnoreCase)) { continue; }
            string? accion = null, sentido = null, activa = null, protocolo = null, app = null;
            var perfiles = new List<string>();
            foreach (string campo in regla.Split('|'))
            {
                int i = campo.IndexOf('=');
                if (i < 0) { continue; }
                string valor = campo[(i + 1)..];
                switch (campo[..i])
                {
                    case "Action": accion = valor; break;
                    case "Dir": sentido = valor; break;
                    case "Active": activa = valor; break;
                    case "Protocol": protocolo = valor; break;
                    case "App": app = valor; break;
                    case "Profile": perfiles.Add(valor); break;
                }
            }
            if (app is null || sentido != "In" || activa != "TRUE" || protocolo is not (null or "17")) { continue; }
            if (!string.Equals(Environment.ExpandEnvironmentVariables(app), buscado, StringComparison.OrdinalIgnoreCase)) { continue; }
            bool enPrivada = perfiles.Count == 0 || perfiles.Contains("Private"), enPublica = perfiles.Count == 0 || perfiles.Contains("Public");
            if (accion == "Block") { privadaNo |= enPrivada; publicaNo |= enPublica; }
            else if (accion == "Allow") { privada |= enPrivada; publica |= enPublica; }
        }
        // En Windows, si una regla deja y otra bloquea, gana la que bloquea.
        privada &= !privadaNo;
        publica &= !publicaNo;
        return privada && publica ? PermisoDeRed.Permitido
            : privadaNo && publicaNo ? PermisoDeRed.Bloqueado
            : privada || publica || privadaNo || publicaNo ? PermisoDeRed.SoloEnParte
            : PermisoDeRed.SinRegla;
    }
}
