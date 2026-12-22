using System;
using System.IO;
using System.Text;

namespace BarotraumaLAN;

/// <summary>Lo que una partida LAN cuenta de si misma a quien pregunta por la red.</summary>
public sealed record Anuncio(
    ulong Id,            // identifica a ESTE servidor: la misma partida se ve por varias redes y se junta por aqui
    string Nombre,
    string Version,
    int Puerto,
    int Jugadores,
    int Maximo,
    bool ConContrasena,
    bool EnRonda);

/// <summary>
/// Pregunta y respuesta para encontrar partidas (UDP). No usa nada del juego: se prueba suelto.
/// La pregunta va rellena hasta <see cref="TamanoPregunta"/> bytes y la respuesta nunca es mayor: asi nadie puede usar
/// un servidor para multiplicar trafico contra otro (amplificacion).
/// </summary>
public static class Protocolo
{
    /// <summary>Puerto de la partida. No es el de fabrica (27015) para no chocar con un servidor normal del juego.</summary>
    public const int PuertoPartida = 27715;
    /// <summary>Puerto donde el servidor contesta a «hay alguien?».</summary>
    public const int PuertoBusqueda = 27716;
    public const int TamanoPregunta = 420;
    public const int MaxNombre = 60;
    /// <summary>Argumento que le dice al servidor que esta partida es LAN. El juego ignora los argumentos que no conoce.</summary>
    public const string Marca = "-barolan";
    /// <summary>Con que codigo se cierra el servidor si el mod no puede hacer su trabajo en esa version del juego.</summary>
    public const int SalidaSinMod = 71;
    /// <summary>Objeto de Windows que existe mientras ese proceso es un servidor LAN en marcha: asi se sabe que lleva el mod.</summary>
    public static string Senal(int proceso) => $"BarotraumaLAN.Servidor.{proceso}";

    private static readonly byte[] MagiaPregunta = Encoding.ASCII.GetBytes("BLAN?1");
    private static readonly byte[] MagiaRespuesta = Encoding.ASCII.GetBytes("BLAN!1");

    public static byte[] Pregunta(ulong ficha)
    {
        byte[] datos = new byte[TamanoPregunta];
        MagiaPregunta.CopyTo(datos, 0);
        BitConverter.TryWriteBytes(datos.AsSpan(MagiaPregunta.Length), ficha);
        return datos;
    }

    public static bool LeerPregunta(ReadOnlySpan<byte> datos, out ulong ficha)
    {
        ficha = 0;
        if (datos.Length != TamanoPregunta || !datos.StartsWith(MagiaPregunta)) { return false; }
        ficha = BitConverter.ToUInt64(datos.Slice(MagiaPregunta.Length, 8));
        return true;
    }

    public static byte[] Respuesta(ulong ficha, Anuncio a)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(MagiaRespuesta);
            w.Write(ficha);
            w.Write(a.Id);
            w.Write((ushort)a.Puerto);
            w.Write((byte)Math.Clamp(a.Jugadores, 0, 255));
            w.Write((byte)Math.Clamp(a.Maximo, 0, 255));
            w.Write((byte)((a.ConContrasena ? 1 : 0) | (a.EnRonda ? 2 : 0)));
            w.Write(Recortar(a.Version, 24));
            w.Write(Recortar(a.Nombre, MaxNombre));
        }
        return ms.ToArray();
    }

    /// <summary>Lee una respuesta que llega de la red: nada de lo que traiga se da por bueno.</summary>
    public static bool LeerRespuesta(byte[] datos, out ulong ficha, out Anuncio? anuncio)
    {
        ficha = 0;
        anuncio = null;
        if (datos.Length > TamanoPregunta || !datos.AsSpan().StartsWith(MagiaRespuesta)) { return false; }
        try
        {
            using var r = new BinaryReader(new MemoryStream(datos, writable: false), Encoding.UTF8);
            r.ReadBytes(MagiaRespuesta.Length);
            ficha = r.ReadUInt64();
            ulong id = r.ReadUInt64();
            int puerto = r.ReadUInt16();
            int jugadores = r.ReadByte(), maximo = r.ReadByte(), rasgos = r.ReadByte();
            string version = Limpio(r.ReadString(), 24), nombre = Limpio(r.ReadString(), MaxNombre);
            if (puerto == 0) { return false; }
            anuncio = new Anuncio(id, nombre, version, puerto, jugadores, maximo, (rasgos & 1) != 0, (rasgos & 2) != 0);
            return true;
        }
        catch (Exception e) when (e is IOException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Texto de fuera listo para pintar: sin controles ni la marca de color del juego (‖…‖), y con tope.</summary>
    public static string Limpio(string texto, int maximo)
    {
        var sb = new StringBuilder(Math.Min(texto.Length, maximo));
        foreach (char c in texto)
        {
            if (sb.Length >= maximo) { break; }
            if (!char.IsControl(c) && c != '\u2016') { sb.Append(c); }
        }
        return sb.ToString().Trim();
    }

    private static string Recortar(string? texto, int maximo) => Limpio(texto ?? "", maximo);
}
