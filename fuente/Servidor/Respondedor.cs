using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;

namespace BarotraumaLAN;

/// <summary>
/// Contesta a las preguntas de «Partida LAN» en su propio hilo. Nunca toca el juego: lee <see cref="Actual"/>, que el
/// hilo principal renueva en cada vuelta.
/// </summary>
internal sealed class Respondedor : IDisposable
{
    private const int MaxPorSegundo = 20;   // por direccion

    public readonly ulong Id = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
    public volatile Anuncio? Actual;
    public readonly string? Error;

    private readonly Socket? zocalo;
    private volatile bool cerrado;

    public Respondedor(int puerto)
    {
        try
        {
            zocalo = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true };
            // Sin esto, Windows convierte en excepcion el «puerto cerrado» de un cliente que ya se fue.
            if (OperatingSystem.IsWindows()) { zocalo.IOControl(unchecked((int)0x9800000C), new byte[4], null); }
            zocalo.Bind(new IPEndPoint(IPAddress.Any, puerto));
        }
        catch (SocketException e)
        {
            Error = $"UDP {puerto} ocupado o no permitido: {e.SocketErrorCode}";
            zocalo?.Dispose();
            zocalo = null;
            return;
        }
        new Thread(Atender) { IsBackground = true, Name = "BarotraumaLAN.Respondedor" }.Start();
    }

    private void Atender()
    {
        byte[] bufer = new byte[65536];   // el mayor datagrama posible: uno que no cupiera daria error y pausaria a todos
        var cuenta = new Dictionary<IPAddress, int>();
        long segundo = 0;
        while (!cerrado)
        {
            try
            {
                EndPoint origen = new IPEndPoint(IPAddress.Any, 0);
                int n = zocalo!.ReceiveFrom(bufer, ref origen);
                if (Actual is not { } anuncio || !Protocolo.LeerPregunta(bufer.AsSpan(0, n), out ulong ficha)) { continue; }

                long ahora = Environment.TickCount64 / 1000;
                if (ahora != segundo) { segundo = ahora; cuenta.Clear(); }
                IPAddress quien = ((IPEndPoint)origen).Address;
                cuenta[quien] = cuenta.GetValueOrDefault(quien) + 1;
                if (cuenta[quien] > MaxPorSegundo) { continue; }

                zocalo.SendTo(Protocolo.Respuesta(ficha, anuncio), origen);
            }
            catch (SocketException) { if (!cerrado) { Thread.Sleep(50); } }
            catch (ObjectDisposedException) { return; }
        }
    }

    public void Dispose()
    {
        cerrado = true;
        zocalo?.Dispose();
    }
}
