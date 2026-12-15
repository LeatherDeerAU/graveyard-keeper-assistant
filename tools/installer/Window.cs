using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

static partial class Setup {
    static string ActionTitle(string action) {
        switch (action) {
            case "install": return T("Установить","Install");
            case "repair": return T("Восстановить","Repair");
            case "update": return T("Обновить","Update");
            case "migrate": return T("Обновить старую сборку","Migrate old version");
            case "remove": return T("Удалить мод","Remove mod");
            case "rollback": return T("Откатить","Roll back");
            default: throw Conflict();
        }
    }
    static void ShowLicenses() {
        using (var dialog = new Form {Text=Name+" · "+T("Лицензии","Licenses"),
            StartPosition=FormStartPosition.CenterScreen, Width=720, Height=500}) {
            dialog.Controls.Add(new TextBox {Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical,
                Dock=DockStyle.Fill, Text=Notices(), SelectionStart=0, SelectionLength=0});
            dialog.ShowDialog();
        }
    }

    static string SelectAction(string root,Plan plan) {
        string selected = null;
        using (var window = new Form {Text=Name, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink,
            StartPosition=FormStartPosition.CenterScreen, FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false, MinimizeBox=false, AutoScaleMode=AutoScaleMode.Font}) {
            var panel = new FlowLayoutPanel {AutoSize=true, FlowDirection=FlowDirection.TopDown, WrapContents=false, Padding=new Padding(16)};
            panel.Controls.Add(new Label {AutoSize=true, MaximumSize=new System.Drawing.Size(560,0),
                Text=root+"\n\n"+T("Установлено  ","Installed  ")+(plan.Current ?? "—")+
                "\n"+T("В установщике  ","In this installer  ")+Build.Label+"  ·  "+Build.ShortHash+
                "\n\n"+(plan.CoreNeeded ? T("Будет добавлен BepInEx 5.4.23.3 x86.","Setup will add BepInEx 5.4.23.3 x86.")
                : T("Существующий BepInEx останется на месте.","Setup keeps your current BepInEx."))+
                "\n"+T("Закрой игру и сделай копию сейвов. Настройки и планы сохранятся.",
                         "Close the game and back up your saves. Settings and plans are preserved.")+
                (plan.Primary == null ? "\n"+T("Для этой сборки нужен другой установщик.","Use the installer matching this version."):"")+
                (Build.Trial ? "\n"+T("Тестовая сборка. Работа на Windows пока не проверена.","Test build. Windows has not been verified."):"")+"\n"});
            var buttons = new FlowLayoutPanel {AutoSize=true, WrapContents=false};
            foreach (string key in new[]{plan.Primary, plan.Previous==null?null:"rollback", plan.CanRemove?"remove":null}) {
                if (key == null) continue;
                string action = key;
                var b = new Button {AutoSize=true, Text=ActionTitle(action)+(action=="rollback"?" → "+plan.Previous:"")};
                b.Click += (sender,e) => { selected=action; window.DialogResult=DialogResult.OK; };
                buttons.Controls.Add(b);
            }
            var licenses = new Button {AutoSize=true, Text=T("Лицензии","Licenses")};
            licenses.Click += (sender,e) => ShowLicenses();
            buttons.Controls.Add(licenses);
            var cancel = new Button {AutoSize=true, Text=T("Отмена","Cancel"), DialogResult=DialogResult.Cancel};
            buttons.Controls.Add(cancel);
            window.CancelButton=cancel;
            panel.Controls.Add(buttons);
            window.Controls.Add(panel);
            return window.ShowDialog()==DialogResult.OK ? selected : null;
        }
    }
    [STAThread]
    static void Main(string[] args) {
        Application.EnableVisualStyles();
        try {
            if (args.Length == 1 && args[0] == "--licenses") { ShowLicenses(); return; }
            string root=null;
            try { root=FindSteam(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string); }
            catch (Exception) { /* allow manual selection */ }
            if (root == null) {
                using (var dlg=new OpenFileDialog { Filter=Game+"|"+Game, Title=T("Выбери Graveyard Keeper.exe","Select Graveyard Keeper.exe"), CheckFileExists=true }) {
                    if (dlg.ShowDialog()!=DialogResult.OK) return;
                    root=Path.GetDirectoryName(dlg.FileName);
                }
            }
            using (var gate = new System.Threading.Mutex(false,@"Local\KeeperAssistantSetup")) {
                if (!gate.WaitOne(0)) throw new IOException(T("Установщик уже открыт.","Setup already open."));
                var plan=Inspect(root);
                var action=SelectAction(root,plan);
                if (action==null) return;
                if ((action=="remove" || action=="rollback") &&
                    MessageBox.Show(ActionTitle(action)+"?\n"+T("Предыдущая копия плагина будет удалена из резерва. Данные игрока сохранятся.",
                    "This clears the previous plugin backup. Player data is kept."),Name,MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
                if (Process.GetProcessesByName("Graveyard Keeper").Length != 0)
                    throw new IOException(T("Закрой Graveyard Keeper и попробуй снова.", "Close Graveyard Keeper and retry."));
                Apply(root,plan,action);
                MessageBox.Show(action=="remove" ? T("Мод удалён. BepInEx и настройки сохранены.","Mod removed. BepInEx and settings kept.") :
                    action=="rollback" ? T("Вернули предыдущую сборку.","Previous build restored.") :
                    T("Готово. Загрузи игру. Версия видна в F8 → шестерёнка → О моде.",
                      "Done. Load a save and check F8 → gear → About."),Name);
            }
        } catch (Exception ex) {
            MessageBox.Show(T("Установка остановлена.\n\n","Setup stopped.\n\n")+ex.Message, Name,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }
}
