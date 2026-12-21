namespace AimCore;

static class Loc
{
    public const string Russian = "ru";
    public const string English = "en";

    public static string Lang { get; private set; } = Russian;
    public static bool IsEnglish => Lang == English;

    public static void Set(string lang) => Lang = lang == English ? English : Russian;

    public static string T(string ru, string en) => IsEnglish ? en : ru;
}

// Показывается один раз при первом запуске, до появления окна и трея; выбор хранится в config.ini.
sealed class LanguageDialog : Form
{
    public string SelectedLanguage { get; private set; } = Loc.Russian;

    public LanguageDialog()
    {
        Text = "AimCore";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ControlBox = false;
        ClientSize = new Size(360, 152);
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9f);

        var title = new Label
        {
            Text = "Выберите язык  ·  Choose language",
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Theme.Text,
            Font = new Font("Segoe UI Semibold", 11f),
            Location = new Point(0, 24),
            Size = new Size(360, 28)
        };
        var ru = new FlatButton { Text = "RUSSIAN", Size = new Size(140, 40), Location = new Point(28, 78), Tag = "accent" };
        var en = new FlatButton { Text = "ENGLISH", Size = new Size(140, 40), Location = new Point(192, 78), Tag = "accent" };
        ru.Click += (_, _) => Pick(Loc.Russian);
        en.Click += (_, _) => Pick(Loc.English);
        Controls.Add(title);
        Controls.Add(ru);
        Controls.Add(en);
        Theme.Apply(this);
    }

    private void Pick(string lang)
    {
        SelectedLanguage = lang;
        DialogResult = DialogResult.OK;
        Close();
    }
}
