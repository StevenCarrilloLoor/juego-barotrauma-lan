using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BarotraumaLAN;

/// <summary>
/// Lo que se recuerda entre partidas. La contrasena no se guarda. El JSON se lee y se escribe campo a campo: el serializador
/// de .NET guarda para siempre los tipos que ve, y eso impide que el juego descargue el mod al desactivarlo.
/// </summary>
internal sealed class Preferencias
{
    public string NombrePartida { get; set; } = "";
    public int Maximo { get; set; } = 8;
    public string UltimaDireccion { get; set; } = "";
    /// <summary>Direcciones donde ya se entro: se les pregunta directamente al buscar.</summary>
    public List<string> Conocidas { get; set; } = new();

    private string fichero = "";

    public static Preferencias Cargar(string carpeta)
    {
        string fichero = Path.Combine(carpeta, "partida-lan.json");
        Preferencias p = new();
        try
        {
            if (File.Exists(fichero) && JsonNode.Parse(File.ReadAllText(fichero)) is JsonObject o)
            {
                p.NombrePartida = (string?)o[nameof(NombrePartida)] ?? "";
                p.Maximo = (int?)o[nameof(Maximo)] ?? p.Maximo;
                p.UltimaDireccion = (string?)o[nameof(UltimaDireccion)] ?? "";
                p.Conocidas = (o[nameof(Conocidas)] as JsonArray)?.Select(n => (string?)n ?? "").Where(c => c.Length > 0).ToList() ?? p.Conocidas;
            }
        }
        // Un fichero estropeado o editado a mano no impide jugar: se empieza de cero.
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException or FormatException or ArgumentException) { p = new(); }
        p.fichero = fichero;
        p.NombrePartida = Protocolo.Limpio(p.NombrePartida, Protocolo.MaxNombre);
        p.Maximo = Math.Clamp(p.Maximo, Anfitrion.MinJugadores, Anfitrion.MaxJugadores);
        return p;
    }

    public void Guardar()
    {
        var o = new JsonObject
        {
            [nameof(NombrePartida)] = NombrePartida,
            [nameof(Maximo)] = Maximo,
            [nameof(UltimaDireccion)] = UltimaDireccion,
            [nameof(Conocidas)] = new JsonArray(Conocidas.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray())
        };
        try { File.WriteAllText(fichero, o.ToJsonString()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Recordar(IPEndPoint punto)
    {
        if (IPAddress.IsLoopback(punto.Address)) { return; }
        string ip = punto.Address.ToString();
        Conocidas.Remove(ip);
        Conocidas.Insert(0, ip);
        if (Conocidas.Count > 12) { Conocidas.RemoveRange(12, Conocidas.Count - 12); }
        Guardar();
    }

    public IEnumerable<IPAddress> Direcciones()
        => Conocidas.Select(c => IPAddress.TryParse(c, out IPAddress? ip) ? ip : null).OfType<IPAddress>();
}
