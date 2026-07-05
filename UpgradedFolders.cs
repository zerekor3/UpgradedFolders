using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

class Program
{
    const string RegKey = @"Software\Classes\Directory\shell\UpgradedFolders";
    const string ClassicClsid = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        if (args.Length > 0)
            Application.Run(new ContinuationForm(args[0]));
        else
            Application.Run(new MainForm());
    }

    public static string InstallDir
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpgradedFolders"); }
    }

    public static string InstallExe
    {
        get { return Path.Combine(InstallDir, "UpgradedFolders.exe"); }
    }

    public static bool IsInstalled()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RegKey))
            return k != null;
    }

    public static void Install()
    {
        Directory.CreateDirectory(InstallDir);
        string self = Application.ExecutablePath;
        if (!string.Equals(self, InstallExe, StringComparison.OrdinalIgnoreCase))
            File.Copy(self, InstallExe, true);

        using (var k = Registry.CurrentUser.CreateSubKey(RegKey))
        {
            k.SetValue("MUIVerb", "Añadir continuación de carpeta");
            k.SetValue("Icon", InstallExe);
            using (var cmd = k.CreateSubKey("command"))
                cmd.SetValue("", "\"" + InstallExe + "\" \"%1\"");
        }
    }

    public static bool MenuClasicoActivo()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(ClassicClsid + @"\InprocServer32"))
            return k != null;
    }

    public static void ActivarMenuClasico()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(ClassicClsid + @"\InprocServer32"))
            k.SetValue("", "");
        ReiniciarExplorer();
    }

    public static void RestaurarMenuWin11()
    {
        Registry.CurrentUser.DeleteSubKeyTree(ClassicClsid, false);
        ReiniciarExplorer();
    }

    static void ReiniciarExplorer()
    {
        var psi = new ProcessStartInfo("cmd.exe", "/c taskkill /f /im explorer.exe & start explorer.exe");
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        psi.CreateNoWindow = true;
        Process.Start(psi);
    }

    public static void Uninstall()
    {
        Registry.CurrentUser.DeleteSubKeyTree(RegKey, false);
        // Borrado diferido de la carpeta de instalación (el exe no puede borrarse a sí mismo en caliente)
        var psi = new ProcessStartInfo("cmd.exe",
            "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + InstallDir + "\"");
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        psi.CreateNoWindow = true;
        Process.Start(psi);
    }
}

// Ventana al abrir el exe con doble clic: instalar / desinstalar
class MainForm : Form
{
    Label lblEstado;
    Button btnInstalar, btnDesinstalar;

    public MainForm()
    {
        Text = "UpgradedFolders";
        Size = new Size(360, 180);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        lblEstado = new Label { Location = new Point(15, 15), AutoSize = true };

        btnInstalar = new Button { Text = "Instalar", Location = new Point(15, 55), Width = 150, Height = 40 };
        btnInstalar.Click += (s, e) =>
        {
            try
            {
                Program.Install();
                if (!Program.MenuClasicoActivo())
                {
                    var r = MessageBox.Show(
                        "Instalado.\n\n¿Quieres que la opción aparezca DIRECTAMENTE al hacer clic derecho, sin pasar por \"Mostrar más opciones\"?\n\n(Activa el menú contextual clásico de Windows. El Explorador se reiniciará un segundo. Se puede revertir al desinstalar.)",
                        "UpgradedFolders", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r == DialogResult.Yes) Program.ActivarMenuClasico();
                }
                else
                {
                    MessageBox.Show("Instalado. Haz clic derecho sobre una carpeta y verás \"Añadir continuación de carpeta\".", "UpgradedFolders");
                }
                Refrescar();
            }
            catch (Exception ex) { MessageBox.Show("Error: " + ex.Message); }
        };

        btnDesinstalar = new Button { Text = "Desinstalar", Location = new Point(180, 55), Width = 150, Height = 40 };
        btnDesinstalar.Click += (s, e) =>
        {
            try
            {
                if (Program.MenuClasicoActivo())
                {
                    var r = MessageBox.Show(
                        "¿Restaurar también el menú contextual moderno de Windows 11?\n(El Explorador se reiniciará un segundo.)",
                        "UpgradedFolders", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r == DialogResult.Yes) Program.RestaurarMenuWin11();
                }
                Program.Uninstall();
                MessageBox.Show("Desinstalado. La entrada del menú y los archivos se han eliminado.", "UpgradedFolders");
                Close();
            }
            catch (Exception ex) { MessageBox.Show("Error: " + ex.Message); }
        };

        Controls.AddRange(new Control[] { lblEstado, btnInstalar, btnDesinstalar });
        Refrescar();
    }

    void Refrescar()
    {
        bool inst = Program.IsInstalled();
        lblEstado.Text = inst ? "Estado: instalado ✔" : "Estado: no instalado";
        btnInstalar.Enabled = !inst;
        btnDesinstalar.Enabled = inst;
    }
}

// Ventana al usar el menú contextual sobre una carpeta
class ContinuationForm : Form
{
    string parent, baseName;
    int next;
    List<int> huecos = new List<int>();
    NumericUpDown numCuantas;
    CheckBox chkHuecos;

    public ContinuationForm(string folderPath)
    {
        Text = "Añadir continuación";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        parent = Path.GetDirectoryName(folderPath);
        string name = Path.GetFileName(folderPath);

        // Separa el nombre base del número final (screenshotsv3 -> "screenshotsv" + 3)
        var m = Regex.Match(name, @"^(.*?)(\d+)$");
        baseName = m.Success ? m.Groups[1].Value : name;

        // Recoge todos los números existentes con ese nombre base
        var existentes = new HashSet<int>();
        if (m.Success) existentes.Add(int.Parse(m.Groups[2].Value));
        foreach (var d in Directory.GetDirectories(parent))
        {
            var m2 = Regex.Match(Path.GetFileName(d), "^" + Regex.Escape(baseName) + @"(\d+)$");
            int n;
            if (m2.Success && int.TryParse(m2.Groups[1].Value, out n)) existentes.Add(n);
        }

        int max = existentes.Count > 0 ? existentes.Max() : 1;
        next = max + 1;

        // Huecos: desde 1 hasta el máximo, las que no existen (si tienes la 2 pero no la 1, sale la 1)
        for (int i = 1; i < max; i++)
            if (!existentes.Contains(i)) huecos.Add(i);

        var lblInfo = new Label
        {
            Text = "Siguiente carpeta: " + baseName + next,
            Location = new Point(15, 15),
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold)
        };

        var lbl = new Label { Text = "¿Cuántas crear?", Location = new Point(15, 50), AutoSize = true };
        numCuantas = new NumericUpDown { Location = new Point(130, 47), Width = 70, Minimum = 0, Maximum = 1000, Value = 1 };

        int y = 85;
        if (huecos.Count > 0)
        {
            string lista = string.Join(", ", huecos.Take(10).Select(h => h.ToString()));
            if (huecos.Count > 10) lista += "… (+" + (huecos.Count - 10) + " más)";
            chkHuecos = new CheckBox
            {
                Text = "Crear también las que faltan: " + lista,
                Location = new Point(15, y),
                Width = 355,
                Height = 40,
                Checked = true
            };
            Controls.Add(chkHuecos);
            y += 45;
        }

        var btnCrear = new Button { Text = "Crear", Location = new Point(15, y), Width = 120, Height = 35 };
        btnCrear.Click += Crear;

        var btnCancelar = new Button { Text = "Cancelar", Location = new Point(150, y), Width = 120, Height = 35 };
        btnCancelar.Click += (s, e) => Close();

        Size = new Size(400, y + 90);
        AcceptButton = btnCrear;
        Controls.AddRange(new Control[] { lblInfo, lbl, numCuantas, btnCrear, btnCancelar });
    }

    void Crear(object sender, EventArgs e)
    {
        try
        {
            if (chkHuecos != null && chkHuecos.Checked)
                foreach (int h in huecos)
                    Directory.CreateDirectory(Path.Combine(parent, baseName + h));

            int cuantas = (int)numCuantas.Value;
            for (int i = 0; i < cuantas; i++)
                Directory.CreateDirectory(Path.Combine(parent, baseName + (next + i)));
            Close();
        }
        catch (Exception ex) { MessageBox.Show("Error: " + ex.Message); }
    }
}
