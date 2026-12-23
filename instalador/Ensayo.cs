using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BaroLan.Instalador;

/// <summary>
/// La ventana puesta a prueba sin nadie delante: fuera de la pantalla, sin tomar el foco, sin portapapeles y sobre juegos de mentira.
/// --captura (salida) [100|150|200] [ancho alto] · --fotogramas (salida) · --recorrido (salida)
/// </summary>
internal static class Ensayo
{
    /// <summary>El propio recorrido se copia como Barotrauma.exe para que haya un «juego» que abrir y cerrar.</summary>
    public const string JuegoDeMentira = "--hacer-de-juego";
    private const string Carpeta = @"D:\Juegos\SteamLibrary\steamapps\common\Barotrauma";
    private const string Larga = @"D:\Juegos\Coleccion de juegos de la familia\SteamLibrary de repuesto en el disco grande\steamapps\common\Barotrauma con una carpeta muy larga";

    public static int Atender(string orden, string[] args)
    {
        if (orden == JuegoDeMentira)
        {
            for (int n = 0; n < 300 && File.Exists(args[1]); n++) { Thread.Sleep(100); }
            return 0;
        }
        if (args.Length < 2) { return 2; }
        string salida = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(salida);
        try
        {
            return orden switch
            {
                "--captura" => Captura(salida, args.Length > 2 ? int.Parse(args[2]) : 100, args.Length > 4 ? int.Parse(args[3]) : 900, args.Length > 4 ? int.Parse(args[4]) : 660),
                "--fotogramas" => Fotogramas(salida),
                _ => new Recorrido(salida).Hacer()
            };
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(salida, "error.txt"), e.ToString());
            return 1;
        }
    }

    // ---- Datos de ejemplo ----

    internal static Momento Con(Estado e, Action<Situacion>? retoque = null, Fase fase = Fase.Mirado)
    {
        var s = new Situacion
        {
            Estado = e, Carpeta = Carpeta, VersionJuego = "1.15.41.0", VersionProbada = "1.15.41.0", JuegoProbado = true, VersionMod = "1.0.0", VersionInstalada = "1.0.0",
            Activo = e is Estado.Instalado or Estado.VersionVieja or Estado.VersionMasNueva
        };
        retoque?.Invoke(s);
        return new Momento { S = s, Fase = fase, Marcas = 12 };
    }

    private static Momento Falla(Motivo motivo, string verbo = "instalar", bool detalles = false, int pegados = 0, string carpeta = Carpeta)
    {
        const string Rel = @"LocalMods\Barotrauma LAN\Textos\English.xml";
        Momento m = Con(Estado.SinInstalar, s => s.Carpeta = carpeta, Fase.Fallado);
        string[] sueltos = Enumerable.Range(1, pegados).Select(i => $@"LocalMods\Barotrauma LAN\Textos\Texto{i}.xml").ToArray();
        m.Verbo = verbo;
        m.Paso = verbo is "abrir" or "seguir" ? null : new Paso { Hecho = pegados > 0 ? 10 : 7, Total = 12, Que = Rel };
        m.Fallo = new Fallo(motivo, "Acceso denegado", Path.Combine(carpeta, Rel), sueltos, new UnauthorizedAccessException());
        m.ConDetalles = detalles || Vistas.ConDetallesDeEntrada(m.Fallo);
        return m;
    }

    private static Momento Falla(Fallo f, string verbo)
    {
        Momento m = Falla(f.Motivo, verbo);
        m.Fallo = f;
        m.ConDetalles = Vistas.ConDetallesDeEntrada(f);
        return m;
    }

    private static Momento Y(Momento m, Action<Momento> retoque)
    {
        retoque(m);
        return m;
    }

    internal static Momento Marcha(int hecho, string que) => new() { S = Con(Estado.SinInstalar).S, Fase = Fase.Trabajando, Marcas = 12, Paso = new Paso { Hecho = hecho, Total = 12, Que = que } };

    private static void SinProbar(Situacion s)
    {
        s.VersionJuego = "1.16.0.0";
        s.JuegoProbado = false;
    }

    private static void Viejo(Situacion s)
    {
        s.VersionJuego = "1.13.4.0";
        s.JuegoProbado = false;
        s.JuegoViejo = true;
    }

    private static IEnumerable<(string Nombre, Momento Momento)> Estados()
    {
        void Nueva(Situacion s) => s.VersionMod = "1.1.0";
        yield return ("E01", new Momento { Fase = Fase.Buscando, Marcas = 12 });
        yield return ("E02", Con(Estado.SinCarpeta, s => s.Carpeta = ""));
        yield return ("E03", Con(Estado.NoEsElJuego, s => s.Carpeta = @"D:\Juegos\Mis descargas"));
        yield return ("E04", Con(Estado.SinInstalar));
        yield return ("E05", Con(Estado.SinInstalar, s => s.JuegoAbierto = true));
        yield return ("E06", Marcha(7, @"Textos\LatinamericanSpanish.xml"));
        yield return ("E07", Con(Estado.Instalado));
        yield return ("E08", Con(Estado.Apagado));
        yield return ("E09", Con(Estado.Incompleto));
        yield return ("E10", Con(Estado.VersionVieja, Nueva));
        yield return ("E11", Con(Estado.VersionMasNueva, s => { Nueva(s); s.VersionInstalada = "1.2.0"; }));
        yield return ("E12", Con(Estado.NuncaAbierto));
        yield return ("E13", Con(Estado.SinInstalar, SinProbar));
        yield return ("E14", Con(Estado.Instalado, null, Fase.Preguntando));
        yield return ("E15", Con(Estado.SinInstalar, null, Fase.Quitado));
        yield return ("E16", Falla(Motivo.SinPermiso));
        yield return ("E16b", Falla(Motivo.SinPermiso, detalles: true));
        yield return ("E17", Falla(Motivo.ArchivoOcupado, pegados: 2));
        yield return ("E18", Con(Estado.Instalado, null, Fase.Abriendo));
        yield return ("CasoFeo", Falla(Motivo.ArchivoOcupado, carpeta: Larga));
        // Los que no estan en el dibujo, y los que mas texto juntan.
        yield return ("X01-listo-con-aviso", Con(Estado.Instalado, SinProbar));
        yield return ("X02-actualizar-con-aviso", Con(Estado.VersionVieja, s => { Nueva(s); SinProbar(s); }));
        yield return ("X03-abierto-con-el-mod", Con(Estado.Instalado, s => s.JuegoAbierto = true));
        yield return ("X04-sin-causa", Falla(Motivo.Otro));
        yield return ("X05-actualizar-ocupado-con-detalles", Falla(Motivo.ArchivoOcupado, "actualizar", true, carpeta: Larga));
        yield return ("X06-desinstalar-sin-comprobar", Falla(Motivo.NoSePudoComprobar, "desinstalar"));
        yield return ("X07-a-medias-con-detalles", Falla(Motivo.ArchivoOcupado, detalles: true, pegados: 5));
        yield return ("X08-estrenando", Con(Estado.NuncaAbierto, s => s.JuegoAbierto = true));
        yield return ("X09-nueva-apagada", Con(Estado.VersionMasNueva, s => { s.VersionInstalada = "1.2.0"; s.Activo = false; }));
        yield return ("X10-quitando", Con(Estado.Instalado, null, Fase.Quitando));
        yield return ("X11-no-abre", Falla(Motivo.Otro, "abrir"));
        yield return ("X12-estrenando-se-abre", Con(Estado.NuncaAbierto, null, Fase.Abriendo));
        yield return ("X13-falto-el-idioma", Y(Con(Estado.NuncaAbierto), m => m.SinIdioma = true));
        yield return ("X14-carpeta-que-tarda", Y(Con(Estado.SinCarpeta, s => s.Carpeta = ""), m => m.Revisando = @"\\192.0.2.10\Juegos\Barotrauma"));
        yield return ("X15-quitar-al-cerrarse", Y(Con(Estado.Instalado, s => s.JuegoAbierto = true), m => m.Pendiente = Orden.Desinstalar));
        yield return ("X16-no-se-pudo-copiar", Y(Falla(Motivo.SinPermiso, detalles: true), m => m.Copiado = false));
        yield return ("X17-otra-ventana", Falla(new Fallo(Motivo.OtraVentana, "Otra ventana del instalador esta cambiando esta carpeta.", Carpeta), "instalar"));
        yield return ("X18-enlace", Falla(Disco.PorEnlace(Path.Combine(Carpeta, "LocalMods")), "actualizar"));
        yield return ("X19-ventana-rota", Falla(new Fallo(Motivo.Otro, "NullReferenceException: Referencia a objeto no establecida como instancia de un objeto.", Carpeta), "seguir"));
        yield return ("X20-se-lo-llevaron", Falla(new Fallo(Motivo.NoEsElJuego, "En esa carpeta no estan Barotrauma.exe y Content\\ContentPackages\\Vanilla.xml.", Carpeta), "instalar"));
        yield return ("X21-juego-viejo", Con(Estado.SinInstalar, Viejo));
        yield return ("X22-listo-con-juego-viejo", Con(Estado.Instalado, Viejo));
    }

    // ---- Capturas ----

    internal static Ventana Oculta(double escala, int ancho, int alto)
    {
        var v = new Ventana(discreta: true, escalaFija: escala);
        v.Show();
        v.Tamano(ancho, alto);
        return v;
    }

    private static Bitmap Foto(Ventana v)
    {
        using var toda = new Bitmap(v.Width, v.Height, PixelFormat.Format24bppRgb);
        v.DrawToBitmap(toda, new Rectangle(Point.Empty, v.Size));
        Point p = v.PointToScreen(Point.Empty);
        return toda.Clone(new Rectangle(p.X - v.Left, p.Y - v.Top, v.ClientSize.Width, v.ClientSize.Height), PixelFormat.Format24bppRgb);
    }

    internal static void Ensenar(Ventana v, Momento m)
    {
        v.Guion.M = m;
        v.Ensenar();
    }

    private static int Captura(string salida, int escala, int ancho, int alto)
    {
        var informe = new List<string>();
        using Ventana v = Oculta(escala / 100.0, ancho, alto);
        v.Movimiento.Apagado = true;
        informe.Add($"{ancho}x{alto} al {escala} % ({v.ClientSize.Width}x{v.ClientSize.Height} pixeles). Letras propias: {(Letra.Titulo.Propia && Letra.Texto.Propia ? "si" : "NO")}");
        int mal = 0;
        foreach ((string nombre, Momento m) in Estados())
        {
            // Un fallo deja el agua donde estaba: hay que venir de instalando.
            if (m.Fase == Fase.Fallado) { Ensenar(v, Marcha(m.Paso?.Hecho ?? 0, m.Paso?.Que ?? "")); }
            Ensenar(v, m);
            using (Bitmap b = Foto(v)) { b.Save(Path.Combine(salida, nombre + ".png"), ImageFormat.Png); }
            List<string> pegas = v.Maqueta!.Pegas.Concat(Pisados(v)).ToList();
            mal += pegas.Count;
            informe.Add((pegas.Count == 0 ? "BIEN  " : "OJO   ") + nombre + (pegas.Count == 0 ? "" : ": " + string.Join(" · ", pegas)));
        }
        informe.Add(mal == 0 ? "TODO CABE" : $"{mal} COSAS QUE MIRAR");
        File.WriteAllLines(Path.Combine(salida, "medidas.txt"), informe, new UTF8Encoding(false));
        return 0;
    }

    private static IEnumerable<string> Pisados(Ventana v)
    {
        List<Control> c = v.Controls.Cast<Control>().Where(x => x.Visible && x is not Rotulo).ToList();
        foreach (Control x in c)
        {
            if (!v.ClientRectangle.Contains(x.Bounds)) { yield return $"«{x.Text}» se sale de la ventana"; }
            if (x is Boton b && Letra.Titulo.Ancho(b.Text, 31 * b.S, .03) > b.Width && Letra.Texto.Ancho(b.Text, 15 * b.S) > b.Width - 8 * b.S) { yield return $"«{b.Text}» no cabe en su boton"; }
            if (x is Detalles { Sobran: > 0 } d) { yield return $"a los detalles les sobran {d.Sobran} renglones (se baja con la rueda o las flechas)"; }
            foreach (Control y in c.SkipWhile(y => y != x).Skip(1)) { if (x.Bounds.IntersectsWith(y.Bounds)) { yield return $"«{x.Text}» pisa a «{y.Text}»"; } }
        }
    }

    private static int Fotogramas(string salida)
    {
        var informe = new List<string>();
        using (Ventana v = Oculta(1, 900, 660))
        {
            double t = 0;
            v.Movimiento.Reloj = () => t;
            Ensenar(v, Marcha(11, "filelist.xml"));
            t = 10000;
            Ensenar(v, Con(Estado.Instalado));
            foreach (int ms in new[] { 0, 540, 720, 900, 1320 })
            {
                t = 10000 + ms;
                v.Avanzar();
                Valores x = v.Valores;
                informe.Add($"{ms,5} ms  agua {x.Agua:0.000}  puerta {x.Puerta:0.000}  amigo {x.Amigo:0.000}  «{v.Maqueta!.Vista.Titulo}» [{v.Maqueta.Vista.Principal?.Texto}]");
                using Bitmap b = Foto(v);
                b.Save(Path.Combine(salida, $"{ms:0000}.png"), ImageFormat.Png);
            }
        }
        foreach (int escala in new[] { 100, 150, 200 })
        {
            using Ventana v = Oculta(escala / 100.0, 900, 660);
            double t = 0;
            v.Movimiento.Reloj = () => t;
            Ensenar(v, Marcha(1, "filelist.xml"));
            t = 10000;
            Ensenar(v, Con(Estado.Instalado));
            using Graphics g = v.CreateGraphics();
            string Fase(string nombre, int desde, int hasta)
            {
                var tiempos = new List<double>();
                for (double ms = desde + 4; ms < hasta; ms += 6)
                {
                    t = 10000 + ms;
                    var c = Stopwatch.StartNew();
                    v.Avanzar();
                    // Fuera de la pantalla Windows no pide pintar: se copia aqui lo que copiaria OnPaint.
                    v.Volcar(g);
                    tiempos.Add(c.Elapsed.TotalMilliseconds);
                }
                tiempos.Sort();
                return $"{nombre} {tiempos[tiempos.Count / 2]:0.0} (peor {tiempos[tiempos.Count - 1]:0.0})";
            }
            string fases = string.Join(" · ", Fase("agua", 0, 540), Fase("puerta", 540, 900), Fase("amigo", 900, 1320));
            var cambio = Stopwatch.StartNew();
            Ensenar(v, Con(Estado.Apagado));
            double estado = cambio.Elapsed.TotalMilliseconds;
            cambio.Restart();
            v.Tamano(890, 655);
            informe.Add($"{escala} %: ms por fotograma, {fases} · cambiar de estado {estado:0} · cambiar de tamano {cambio.Elapsed.TotalMilliseconds:0}");
        }
        File.WriteAllLines(Path.Combine(salida, "tiempos.txt"), informe, new UTF8Encoding(false));
        return 0;
    }
}
