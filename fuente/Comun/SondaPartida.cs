using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace BarotraumaLAN;

/// <summary>
/// Pregunta a un puerto si hay un servidor de Barotrauma sin entrar en el: un saludo de Lidgren (la red del juego) con un
/// identificador de aplicacion que no es el suyo. El servidor contesta «Wrong application identifier!» y no apunta nada
/// (medido en el laboratorio: ni registro, ni cliente pendiente, ni veto). Vale para cualquier servidor por IP, lleve
/// este mod o no.
/// </summary>
public static class SondaPartida
{
    private const byte TipoConnect = 131, TipoDisconnect = 135;

    public static byte[] Saludo()
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write("barolan-sonda");
            w.Write(Random.Shared.NextInt64());
            w.Write((float)(Environment.TickCount64 % 100000) / 1000f);
        }
        byte[] carga = ms.ToArray(), datos = new byte[5 + carga.Length];
        datos[0] = TipoConnect;
        BitConverter.TryWriteBytes(datos.AsSpan(3), (ushort)(carga.Length * 8));
        carga.CopyTo(datos, 5);
        return datos;
    }

    public static bool EsRespuesta(ReadOnlySpan<byte> datos) => datos.Length >= 5 && datos[0] == TipoDisconnect;
}
