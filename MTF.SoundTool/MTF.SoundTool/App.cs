/*
    This file is part of MTF Sound Tool.
    MTF Sound Tool is free software: you can redistribute it
    and/or modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation, either version 3 of
    the License, or (at your option) any later version.
    MTF Sound Tool is distributed in the hope that it will
    be useful, but WITHOUT ANY WARRANTY; without even the implied
    warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
    See the GNU General Public License for more details.
    You should have received a copy of the GNU General Public License
    along with MTF Sound Tool. If not, see <https://www.gnu.org/licenses/>6.
*/

using DevExpress.LookAndFeel;
using DevExpress.Utils;
using DevExpress.Utils.CommonDialogs;
using DevExpress.Security;
using DevExpress.Utils.Svg;
using DevExpress.XtraBars.Docking2010;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.ButtonsPanelControl;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraGrid.Views.Base;
using MTF.SoundTool.Base.Helpers;
using MTF.SoundTool.Base.Types;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MTF.SoundTool
{
    public partial class App : XtraForm
    {
        private static string ApplicationDirectory => AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        private static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MTF.SoundTool", "settings.json");

        private AppSettings Settings { get; set; }
        private WavePlayer Player { get; } = new WavePlayer();
        private System.Windows.Forms.Timer PlaybackTimer { get; } = new System.Windows.Forms.Timer { Interval = 100 };
        private RepositoryItemButtonEdit PauseSPACButtonEdit { get; set; }
        private RepositoryItemButtonEdit PauseSoundFileButton { get; set; }
        private GroupBoxButton STRQSoundsButton { get; set; }
        private GroupBoxButton STRQRequestsButton { get; set; }
        private RepositoryItemLookUpEdit STRQSoundEditor { get; set; }
        private SPAC SPACFile { get; set; }
        private STRQ STRQFile { get; set; }
        private List<SCGI> ToConvertFiles { get; set; }

        public App() => InitializeComponent();

        private const string PauseImage = "<?xml version='1.0' encoding='UTF-8'?><svg x=\"0px\" y=\"0px\" viewBox=\"0 0 32 32\" version=\"1.1\" xmlns=\"http://www.w3.org/2000/svg\"><style type=\"text/css\">.Blue{fill:#1177D7;}</style><path d=\"M8,5c0-0.6,0.4-1,1-1h4c0.6,0,1,0.4,1,1v22c0,0.6-0.4,1-1,1H9c-0.6,0-1-0.4-1-1V5z M18,5c0-0.6,0.4-1,1-1h4c0.6,0,1,0.4,1,1v22c0,0.6-0.4,1-1,1h-4c-0.6,0-1-0.4-1-1V5z\" class=\"Blue\" /></svg>";

        private static RepositoryItemButtonEdit CreatePauseButton(GridControl Grid, EventHandler Click)
        {
            RepositoryItemButtonEdit PauseButton = new RepositoryItemButtonEdit();
            PauseButton.AutoHeight = false;
            PauseButton.TextEditStyle = TextEditStyles.HideTextEditor;
            PauseButton.Buttons.Clear();

            EditorButton Button = new EditorButton(ButtonPredefines.Glyph);
            Button.ToolTip = "Pause";
            Button.ImageOptions.SvgImage = SvgImage.FromStream(new MemoryStream(Encoding.UTF8.GetBytes(PauseImage)));
            Button.ImageOptions.SvgImageSize = new System.Drawing.Size(12, 12);

            PauseButton.Buttons.Add(Button);
            PauseButton.Click += Click;
            Grid.RepositoryItems.Add(PauseButton);

            return PauseButton;
        }

        private bool IsPlaying(object Source)
        {
            return Source != null && Source == Player.Source && Player.IsActive && !Player.IsPaused;
        }

        private void RefreshPlayButtons()
        {
            SPACDataGridView.LayoutChanged();
            SoundGridView.LayoutChanged();
        }

        private void TogglePlayback(object Source, Func<WAVE> CreateWAVE)
        {
            if (Source == null)
                return;

            if (Source == Player.Source && Player.IsActive)
            {
                if (Player.IsPaused)
                    Player.Resume();
                else
                    Player.Pause();
            }
            else
                Player.Play(CreateWAVE(), Source);

            PlaybackTimer.Enabled = Player.IsActive;
            RefreshPlayButtons();
        }

        private void StopPlayback()
        {
            Player.Stop();
            PlaybackTimer.Enabled = false;
            RefreshPlayButtons();
        }

        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            if (Player.IsFinished)
                StopPlayback();
        }

        private void PlayGrid_CustomRowCellEdit(object sender, CustomRowCellEditEventArgs e)
        {
            GridView View = (GridView)sender;

            if (!IsPlaying(View.GetRow(e.RowHandle)))
                return;

            if (e.Column == SPCPlaySoundColumn)
                e.RepositoryItem = PauseSPACButtonEdit;
            else if (e.Column == SoundPlayColumn)
                e.RepositoryItem = PauseSoundFileButton;
        }

        private async Task<bool> RunBatch(string Caption, int Total, Action<int> Work)
        {
            string BaseTitle = Text;
            bool Running = true;
            Exception Failure = null;

            IProgress<int> Progress = new Progress<int>(Done =>
            {
                if (Running)
                    Text = $"{BaseTitle} - {Caption} {Done}/{Total}";
            });

            Enabled = false;
            UseWaitCursor = true;

            try
            {
                await Task.Run(() =>
                {
                    for (int i = 0; i < Total; i++)
                    {
                        Work(i);
                        Progress.Report(i + 1);
                    }
                });
            }
            catch (Exception Ex)
            {
                Failure = Ex;
            }
            finally
            {
                Running = false;
                Text = BaseTitle;
                UseWaitCursor = false;
                Enabled = true;
            }

            if (Failure == null)
                return true;

            XtraMessageBox.Show(Failure.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }

        private XtraFolderBrowserDialog CreateFolderDialog(string Title)
        {
            XtraFolderBrowserDialog Dialog = new XtraFolderBrowserDialog();
            Dialog.DialogStyle = FolderBrowserDialogStyle.Wide;
            Dialog.Title = Title;
            Dialog.Description = Title;
            Dialog.ShowNewFolderButton = true;

            return Dialog;
        }

        private bool ShowFolderDialog(XtraFolderBrowserDialog Dialog)
        {
            if (Directory.Exists(Settings.LastFolder))
                Dialog.SelectedPath = Settings.LastFolder;

            if (Dialog.ShowDialog(this) != DialogResult.OK)
                return false;

            Settings.LastFolder = Dialog.SelectedPath;
            SaveSettings();

            return true;
        }

        private bool ShowFileDialog(FileDialogBase Dialog)
        {
            Dialog.RestoreDirectory = true;

            if (Directory.Exists(Settings.LastFileFolder))
                Dialog.InitialDirectory = Settings.LastFileFolder;

            if (Dialog.ShowDialog(this) != DialogResult.OK)
                return false;

            Settings.LastFileFolder = Path.GetDirectoryName(Dialog.FileName);
            SaveSettings();

            return true;
        }

        private T ReadFile<T>(Func<T> Reader) where T : class
        {
            try
            {
                return Reader();
            }
            catch (MTFCorruptedFileException Ex)
            {
                XtraMessageBox.Show(Ex.Message, "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
            catch (MTFFormatException Ex)
            {
                XtraMessageBox.Show(Ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return null;
            }
        }

        private static AppSettings LoadSettings()
        {
            AppSettings Settings = new AppSettings();

            try
            {
                if (File.Exists(SettingsPath))
                    Settings = Serializer.DeserializeAppSettings(Serializer.ReadDataFile(SettingsPath)) ?? new AppSettings();
                else if (File.Exists(ApplicationDirectory + "/MTFSoundTool.exe.config") && File.ReadAllText(ApplicationDirectory + "/MTFSoundTool.exe.config").Contains(AppSettings.LightPalette))
                    Settings.Palette = AppSettings.LightPalette;
            }
            catch (Exception) { }

            if (Settings.Palette != AppSettings.DarkPalette && Settings.Palette != AppSettings.LightPalette)
                Settings.Palette = AppSettings.DarkPalette;

            return Settings;
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                Serializer.WriteDataFile(SettingsPath, Serializer.SerializeAppSettings(Settings));
            }
            catch (Exception) { }
        }

        private async void App_Load(object sender, EventArgs e)
        {
            Settings = LoadSettings();
            ThemeRadioGroup.EditValue = Settings.Palette;
            UserLookAndFeel.Default.SetSkinStyle(UserLookAndFeel.Default.ActiveSkinName, Settings.Palette);

            FormBorderStyle = FormBorderStyle.FixedSingle;

            ThemeRadioGroup.Enabled = false;
            GitHubButton.Enabled = false;
            ForumButton.Enabled = false;

            SPACFileNameTextEdit.Text = "No SPC file loaded.";
            OpenSPACFileButton.Enabled = false;
            SaveSPACFileButton.Enabled = false;
            CloseSPACFileButton.Enabled = false;
            ExtractSPACDataButton.Enabled = false;
            ReplaceSPACDataButton.Enabled = false;
            ExtractSPACDecodedCheckEdit.Enabled = false;

            STRQFileNameTextEdit.Text = "No STQ file loaded.";
            OpenSTRQFileButton.Enabled = false;
            SaveSTRQFileButton.Enabled = false;
            CloseSTRQFileButton.Enabled = false;
            SyncSTRQAudioButton.Enabled = false;
            AddSTRQDataButton.Enabled = false;
            RemoveSTRQDataButton.Enabled = false;

            SoundConversionTextEdit.Text = "No sound file loaded.";
            OpenFilesButton.Enabled = false;
            ClearFilesButton.Enabled = false;
            SaveFilesButton.Enabled = false;
            ConversionTypeComboBox.Enabled = false;
            SampleRateComboBox.Enabled = false;
            ChannelsComboBox.Enabled = false;

            bool UpdateAllowed = await CheckForToolUpdate();

            if (UpdateAllowed)
                return;

            SetupControls();
        }

        private async Task<bool> CheckForToolUpdate(bool IgnoreUpdater = false)
        {
            if (!IgnoreUpdater)
            {
                bool UpdaterMustUpdate = await CheckForUpdaterUpdate();

                if (UpdaterMustUpdate)
                    return true;
            }

            bool HasConnection = await WebHelper.TestConnection("https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool/latest.txt");

            if (!HasConnection)
            {
                return false;
            }

            Text = "MT Framework - Sound Tool - Checking Tool Version";

            try
            {
                string LatestVerion = await WebHelper.DownloadString("https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool/latest.txt");

                Assembly CurApp = Assembly.GetExecutingAssembly();
                AssemblyName CurName = new AssemblyName(CurApp.FullName);

                Version Current = CurName.Version;

                if (!Utility.IsNewerVersion(Current, LatestVerion))
                    return false;

                if (XtraMessageBox.Show("A new version is available. Would you like to update it now?", "Info", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    string AppDirectory = ApplicationDirectory;
                    string UpdaterDirectory = AppDirectory + "/updater/";

                    if (!Directory.Exists(UpdaterDirectory))
                        Directory.CreateDirectory(UpdaterDirectory);

                    AppVersion _version = new AppVersion()
                    {
                        FileRoute = "https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool/latest.zip",
                    };

                    Serializer.WriteDataFile(UpdaterDirectory + "updateapp.json", Serializer.SerializeAppVersion(_version));

                    Process.Start(AppDirectory + "/Updater.exe");
                    Application.Exit();

                    return true;
                }

                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private async Task<bool> CheckForUpdaterUpdate()
        {
            bool HasConnection = await WebHelper.TestConnection("https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool.Updater/latest.txt");

            if (!HasConnection)
            {
                return false;
            }

            Text = "MT Framework - Sound Tool - Checking Updater Version";

            try
            {
                string LatestVerion = await WebHelper.DownloadString("https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool.Updater/latest.txt");
                string FilePath = ApplicationDirectory + "/updater.exe";

                Version Current = File.Exists(FilePath) ? AssemblyName.GetAssemblyName(FilePath).Version : new Version(0, 0, 0, 0);

                if (!Utility.IsNewerVersion(Current, LatestVerion))
                    return false;

                string AppDirectory = ApplicationDirectory;
                string UpdaterDirectory = AppDirectory + "/updater/";

                if (!Directory.Exists(UpdaterDirectory))
                    Directory.CreateDirectory(UpdaterDirectory);

                DownloadUpdater(UpdaterDirectory + "latest.zip");

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private async void DownloadUpdater(string ZipPath)
        {
            try
            {
                await WebHelper.DownloadFile("https://raw.githubusercontent.com/LuBuCake/MTF.SoundTool/main/MTF.SoundTool/MTF.SoundTool.Versioning/MTF.SoundTool.Updater/latest.zip", ZipPath, new Progress<int>(Percentage => Text = $"MT Framework - Sound Tool - Downloading Updater {Percentage}%"));

                Text = "MT Framework - Sound Tool - Extracting Updater";
                await ExtractLatestPackage();
                await CheckForToolUpdate(true);
            }
            catch (Exception)
            {
            }

            SetupControls();
        }

        private async Task ExtractLatestPackage()
        {
            string AppDirectory = ApplicationDirectory + Path.DirectorySeparatorChar;
            string ZipPath = AppDirectory + "/updater/latest.zip";

            using (ZipArchive archive = ZipFile.OpenRead(ZipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string destinationPath = Path.GetFullPath(Path.Combine(AppDirectory, entry.FullName));

                    if (!destinationPath.StartsWith(AppDirectory, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (destinationPath.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    {
                        if (!Directory.Exists(destinationPath))
                            Directory.CreateDirectory(destinationPath);

                        continue;
                    }

                    try
                    {
                        await Task.Run(() => entry.ExtractToFile(destinationPath, true));
                    }
                    catch (Exception)
                    {
                        // ignore
                    }
                }
            }

            Directory.Delete(AppDirectory + "/updater/", true);
        }

        private void SetupControls()
        {
            Text = "MT Framework - Sound Tool";

            MainTabControl.SelectedPageChanged += ChangePageControl;
            SizeChanged += Control_SizeChanged;
            ThemeRadioGroup.SelectedIndexChanged += Theme_IndexChanged;
            GitHubButton.Click += OpenLink_Click;
            ForumButton.Click += OpenLink_Click;

            OpenSPACFileButton.Click += OpenSPACFile_Click;
            SaveSPACFileButton.Click += SaveSPACFile_Click;
            CloseSPACFileButton.Click += CloseSPACFile_Click;
            PlayButtonEdit.Click += PlaySPACSound_Click;
            ExtractButtonEdit.Click += ExtractSPACSound_Click;
            ReplaceButtonEdit.Click += ReplaceSPACSound_Click;
            ExtractSPACDataButton.Click += ExtractSPACData_Click;
            ReplaceSPACDataButton.Click += ReplaceSPACData_Click;

            OpenSTRQFileButton.Click += OpenSTRQFile_Click;
            SaveSTRQFileButton.Click += SaveSTRQFile_Click;
            CloseSTRQFileButton.Click += CloseSTRQFile_Click;
            SyncSTRQAudioButton.Click += SyncSTRQAudio_Click;
            AddSTRQDataButton.Click += AddSTRQData_Click;
            RemoveSTRQDataButton.Click += RemoveSTRQData_Click;
            STRQGridView.CellValueChanged += STRQGrid_CellValueChanged;
            STRQRequestGridView.CellValueChanged += STRQRequestGrid_CellValueChanged;
            SetupSTRQViews();

            OpenFilesButton.Click += LoadFiles_Click;
            SoundDataGridControl.AllowDrop = true;
            SoundDataGridControl.DragEnter += SoundGrid_DragEnter;
            SoundDataGridControl.DragDrop += SoundGrid_DragDrop;
            ClearFilesButton.Click += ClearFiles_Click;
            SaveFilesButton.Click += SaveFiles_Click;
            PlaySoundFileButton.Click += PlaySoundFile_Click;
            RemoveSoundFileButton.Click += RemoveSoundFile_Click;
            ConversionTypeComboBox.SelectedIndexChanged += ConversionType_IndexChanged;

            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: WAVE", "WAVE"));
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: FWSE", "FWSE"));
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: XSEW", "XSEW"));
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: MADP", "MCA"));
            ConversionTypeComboBox.SelectedIndex = 0;

            SampleRateComboBox.SelectedIndexChanged += ConversionType_IndexChanged;
            SampleRateComboBox.Properties.Items.Add(new ListItem("Same rate", 0));

            foreach (int SampleRate in new[] { 22050, 24000, 32000, 44100, 48000 })
                SampleRateComboBox.Properties.Items.Add(new ListItem($"{SampleRate} Hz", SampleRate));

            SampleRateComboBox.SelectedIndex = 0;

            ChannelsComboBox.SelectedIndexChanged += ConversionType_IndexChanged;
            ChannelsComboBox.Properties.Items.Add(new ListItem("Same ch.", 0));
            ChannelsComboBox.Properties.Items.Add(new ListItem("Mono", 1));
            ChannelsComboBox.Properties.Items.Add(new ListItem("Stereo", 2));
            ChannelsComboBox.SelectedIndex = 0;

            new GridSelector(STRQGridView);
            new GridSelector(STRQRequestGridView);

            FormBorderStyle = FormBorderStyle.Sizable;

            ThemeRadioGroup.Enabled = true;
            GitHubButton.Enabled = true;
            ForumButton.Enabled = true;

            OpenSPACFileButton.Enabled = true;
            SaveSPACFileButton.Enabled = true;
            CloseSPACFileButton.Enabled = true;
            ExtractSPACDataButton.Enabled = true;
            ReplaceSPACDataButton.Enabled = true;
            ExtractSPACDecodedCheckEdit.Enabled = true;

            OpenSTRQFileButton.Enabled = true;
            SaveSTRQFileButton.Enabled = true;
            CloseSTRQFileButton.Enabled = true;
            SyncSTRQAudioButton.Enabled = true;
            AddSTRQDataButton.Enabled = true;
            RemoveSTRQDataButton.Enabled = true;

            OpenFilesButton.Enabled = true;
            ClearFilesButton.Enabled = true;
            SaveFilesButton.Enabled = true;
            ConversionTypeComboBox.Enabled = true;
            SampleRateComboBox.Enabled = true;
            ChannelsComboBox.Enabled = true;

            PauseSPACButtonEdit = CreatePauseButton(SPACDataGridControl, PlaySPACSound_Click);
            PauseSoundFileButton = CreatePauseButton(SoundDataGridControl, PlaySoundFile_Click);
            SPACDataGridView.CustomRowCellEdit += PlayGrid_CustomRowCellEdit;
            SoundGridView.CustomRowCellEdit += PlayGrid_CustomRowCellEdit;
            PlaybackTimer.Tick += PlaybackTimer_Tick;
            FormClosed += (sender, e) => Player.Dispose();

            ChangePageControl(null, null);
        }

        private void ChangePageControl(object sender, EventArgs e)
        {
            string SelectedTabName = MainTabControl.SelectedTabPage.Name;

            switch (SelectedTabName)
            {
                case "SPACEditorTab":
                    SPACFileNameTextEdit.Visible = true;
                    OpenSPACFileButton.Visible = true;
                    SaveSPACFileButton.Visible = true;
                    CloseSPACFileButton.Visible = true;
                    ExtractSPACDataButton.Visible = true;
                    ExtractSPACDecodedCheckEdit.Visible = true;
                    ReplaceSPACDataButton.Visible = true;

                    STRQFileNameTextEdit.Visible = false;
                    OpenSTRQFileButton.Visible = false;
                    SaveSTRQFileButton.Visible = false;
                    CloseSTRQFileButton.Visible = false;
                    SyncSTRQAudioButton.Visible = false;
                    AddSTRQDataButton.Visible = false;
                    RemoveSTRQDataButton.Visible = false;

                    SoundConversionTextEdit.Visible = false;
                    OpenFilesButton.Visible = false;
                    ClearFilesButton.Visible = false;
                    SaveFilesButton.Visible = false;
                    ConversionTypeComboBox.Visible = false;
                    SampleRateComboBox.Visible = false;
                    ChannelsComboBox.Visible = false;
                    break;
                case "STQREditorTab":
                    SPACFileNameTextEdit.Visible = false;
                    OpenSPACFileButton.Visible = false;
                    SaveSPACFileButton.Visible = false;
                    CloseSPACFileButton.Visible = false;
                    ExtractSPACDataButton.Visible = false;
                    ExtractSPACDecodedCheckEdit.Visible = false;
                    ReplaceSPACDataButton.Visible = false;

                    STRQFileNameTextEdit.Visible = true;
                    OpenSTRQFileButton.Visible = true;
                    SaveSTRQFileButton.Visible = true;
                    CloseSTRQFileButton.Visible = true;
                    SyncSTRQAudioButton.Visible = true;
                    AddSTRQDataButton.Visible = true;
                    RemoveSTRQDataButton.Visible = true;

                    SoundConversionTextEdit.Visible = false;
                    OpenFilesButton.Visible = false;
                    ClearFilesButton.Visible = false;
                    SaveFilesButton.Visible = false;
                    ConversionTypeComboBox.Visible = false;
                    SampleRateComboBox.Visible = false;
                    ChannelsComboBox.Visible = false;
                    break;
                case "SoundEditorTab":
                    SPACFileNameTextEdit.Visible = false;
                    OpenSPACFileButton.Visible = false;
                    SaveSPACFileButton.Visible = false;
                    CloseSPACFileButton.Visible = false;
                    ExtractSPACDataButton.Visible = false;
                    ExtractSPACDecodedCheckEdit.Visible = false;
                    ReplaceSPACDataButton.Visible = false;

                    STRQFileNameTextEdit.Visible = false;
                    OpenSTRQFileButton.Visible = false;
                    SaveSTRQFileButton.Visible = false;
                    CloseSTRQFileButton.Visible = false;
                    SyncSTRQAudioButton.Visible = false;
                    AddSTRQDataButton.Visible = false;
                    RemoveSTRQDataButton.Visible = false;

                    SoundConversionTextEdit.Visible = true;
                    OpenFilesButton.Visible = true;
                    ClearFilesButton.Visible = true;
                    SaveFilesButton.Visible = true;
                    ConversionTypeComboBox.Visible = true;
                    SampleRateComboBox.Visible = true;
                    ChannelsComboBox.Visible = true;
                    break;
            }
        }

        private void OpenLink_Click(object sender, EventArgs e)
        {
            SimpleButton SB = sender as SimpleButton;

            if (XtraMessageBox.Show("This will open up a page on your browser, confirm?", "Info", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                switch (SB.Name)
                {
                    case "GitHubButton":
                        Process.Start("https://github.com/LuBuCake/MTF.SoundTool");
                        break;
                    case "ForumButton":
                        Process.Start("https://residentevilmodding.boards.net/thread/15557/mt-framework-sound-tool");
                        break;
                }
            }
        }

        private void Control_SizeChanged(object sender, EventArgs e)
        {
            int AdditiveHeight = Height - MinimumSize.Height;
            MainTabControl.Height = MainTabControl.MinimumSize.Height + AdditiveHeight;
            STRQDataGP.Height = STRQDataGP.MinimumSize.Height + AdditiveHeight;
            STRQDataGridControl.Height = STRQDataGridControl.MinimumSize.Height + AdditiveHeight;
            STRQRequestGridControl.Height = STRQRequestGridControl.MinimumSize.Height + AdditiveHeight;
            SPACDataGP.Height = SPACDataGP.MinimumSize.Height + AdditiveHeight;
            SPACDataGridControl.Height = SPACDataGridControl.MinimumSize.Height + AdditiveHeight;
            SoundDataGP.Height = SoundDataGP.MinimumSize.Height + AdditiveHeight;
            SoundDataGridControl.Height = SoundDataGridControl.MinimumSize.Height + AdditiveHeight;
        }

        private void Theme_IndexChanged(object sender, EventArgs e)
        {
            Settings.Palette = ThemeRadioGroup.EditValue.ToString();
            UserLookAndFeel.Default.SetSkinStyle(UserLookAndFeel.Default.ActiveSkinName, Settings.Palette);
            SaveSettings();
        }

        private void OpenSPACFile_Click(object sender, EventArgs e)
        {
            using (XtraOpenFileDialog OFD = new XtraOpenFileDialog())
            {
                OFD.Filter = "SPC files (*.spc)|*.spc";
                OFD.Title = "Load SPC";

                if (ShowFileDialog(OFD))
                {
                    SPACFile = ReadFile(() => SPACHelper.ReadSPAC(OFD.FileName));

                    if (SPACFile == null)
                        return;

                    string SPACNameSafe = OFD.SafeFileName.ToLower();

                    if (SPACNameSafe.Contains(".spc"))
                        SPACNameSafe = SPACNameSafe.Replace(".spc", "");

                    SPACFileNameTextEdit.Text = "SPC: " + SPACNameSafe;

                    switch (SPACFile.Version)
                    {
                        case (int)SPACVersion.LostPlanet:
                        case (int)SPACVersion.RE5:
                            SPACDataGridControl.DataSource = SPACFile.FWSEFiles;
                            break;
                        case (int)SPACVersion.RE6:
                            SPACDataGridControl.DataSource = SPACFile.XSEWFiles;
                            break;
                    }
                }
            }
        }

        private void SaveSPACFile_Click(object sender, EventArgs e)
        {
            if (SPACFile == null)
            {
                XtraMessageBox.Show("There isn't any SPC file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            using (XtraSaveFileDialog SFD = new XtraSaveFileDialog())
            {
                SFD.Filter = "SPC files (*.spc)|*.spc";
                SFD.Title = "Save SPC";

                if (ShowFileDialog(SFD))
                {
                    SPACHelper.WriteSPAC(SFD.FileName, SPACFile);
                    XtraMessageBox.Show("SPC file saved sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void CloseSPACFile_Click(object sender, EventArgs e)
        {
            if (SPACFile == null)
            {
                XtraMessageBox.Show("There isn't any SPC file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            StopPlayback();

            SPACFile = null;
            SPACFileNameTextEdit.Text = "No SPC file loaded.";
            SPACDataGridControl.DataSource = null;
        }

        private void OpenSTRQFile_Click(object sender, EventArgs e)
        {
            using (XtraOpenFileDialog OFD = new XtraOpenFileDialog())
            {
                OFD.Filter = "STQ files (*.stq *.stqr)|*.stq;*.stqr";
                OFD.Title = "Load STQ";

                if (ShowFileDialog(OFD))
                {
                    STRQFile = ReadFile(() => STRQHelper.ReadSTRQ(OFD.FileName));

                    if (STRQFile == null)
                        return;

                    string STQNameSafe = OFD.SafeFileName.ToLower();

                    if (STQNameSafe.Contains(".stqr"))
                        STQNameSafe = STQNameSafe.Replace(".stqr", "");

                    if (STQNameSafe.Contains(".stq"))
                        STQNameSafe = STQNameSafe.Replace(".stq", "");

                    STRQFileNameTextEdit.Text = "STQ: " + STQNameSafe;

                    STRQDataGridControl.DataSource = STRQFile.STRQEntries;
                    STRQRequestGridControl.DataSource = STRQFile.Requests;
                    STRQRequestsButton.Enabled = STRQFile.Requests != null;
                    UpdateSTRQSoundList();

                    if (STRQFile.Requests == null)
                        STRQSoundsButton.Checked = true;
                }
            }
        }

        private void SaveSTRQFile_Click(object sender, EventArgs e)
        {
            if (STRQFile == null)
            {
                XtraMessageBox.Show("There isn't any STQ file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            using (XtraSaveFileDialog SFD = new XtraSaveFileDialog())
            {
                if (STRQFile.Format == "STQR")
                    SFD.Filter = "STQR files (*.stqr)|*.stqr";
                else
                    SFD.Filter = "STQ files (*.stq)|*.stq";

                SFD.Title = "Save STQ";

                if (ShowFileDialog(SFD))
                {
                    STRQHelper.WriteSTRQ(SFD.FileName, STRQFile);
                    XtraMessageBox.Show("STQ file saved sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void CloseSTRQFile_Click(object sender, EventArgs e)
        {
            if (STRQFile == null)
            {
                XtraMessageBox.Show("There isn't any STQ file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            STRQFile = null;
            STRQFileNameTextEdit.Text = "No STQ file loaded.";
            STRQDataGridControl.DataSource = null;
            STRQRequestGridControl.DataSource = null;
            STRQRequestsButton.Enabled = true;
        }

        private async void SyncSTRQAudio_Click(object sender, EventArgs e)
        {
            if (STRQFile == null)
            {
                XtraMessageBox.Show("There isn't any STQ file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            using (XtraFolderBrowserDialog FBD = CreateFolderDialog("Select the folder with the audio files referenced by this STQ (subfolders are searched too)"))
            {
                if (!ShowFolderDialog(FBD))
                    return;

                string[] AudioExtensions = { ".sngw", ".ogg", ".mca", ".wav", ".xsew", ".fwse" };
                string Folder = FBD.SelectedPath;
                List<STRQEntry> Entries = STRQFile.STRQEntries;
                SoundInfo[] Infos = new SoundInfo[Entries.Count];
                List<string> Errors = new List<string>();
                ILookup<string, string> SoundFiles = null;

                if (!await RunBatch("Indexing", 1, i => SoundFiles = Directory.EnumerateFiles(Folder, "*.*", SearchOption.AllDirectories).Where(x => AudioExtensions.Contains(Path.GetExtension(x).ToLowerInvariant())).ToLookup(x => Path.GetFileNameWithoutExtension(x), StringComparer.OrdinalIgnoreCase)))
                    return;

                bool Completed = await RunBatch("Reading", Entries.Count, i =>
                {
                    string SoundFile = STRQHelper.FindSoundFile(Entries[i], SoundFiles);

                    if (SoundFile == null)
                    {
                        Errors.Add($"{Entries[i].Path}{Entries[i].Name}: Audio file not found.");
                        return;
                    }

                    try
                    {
                        Infos[i] = SoundFormatHelper.GetSoundInfo(SoundFile);
                    }
                    catch (MTFFormatException Ex)
                    {
                        Errors.Add(Ex.Message);
                    }
                });

                if (!Completed)
                    return;

                int Updated = 0;
                int Unchanged = 0;

                for (int i = 0; i < Entries.Count; i++)
                {
                    if (Infos[i] == null)
                        continue;

                    if (STRQHelper.ApplySoundInfo(STRQFile, Entries[i], Infos[i]))
                        Updated++;
                    else
                        Unchanged++;
                }

                STRQDataGridControl.RefreshDataSource();

                string Summary = $"{Updated} entries updated, {Unchanged} already matched and {Errors.Count} skipped. Remember to save the STQ file.";

                if (Errors.Count == 0)
                    XtraMessageBox.Show(Summary, "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    ShowSkippedFiles(Summary, Errors);
            }
        }

        private void STRQGrid_CellValueChanged(object sender, CellValueChangedEventArgs e)
        {
            if (STRQFile == null)
                return;

            STRQHelper.UpdateEntries(STRQFile);
            STRQDataGridControl.RefreshDataSource();
            UpdateSTRQSoundList();
        }

        private void STRQRequestGrid_CellValueChanged(object sender, CellValueChangedEventArgs e)
        {
            if (STRQFile?.Requests == null || e.Column != STQRequestSoundColumn)
                return;

            if (STRQRequestGridView.GetRow(e.RowHandle) is STRQRequest Request)
                STRQHelper.AssignSound(STRQFile, Request, Request.SoundIndex);

            STRQRequestGridControl.RefreshDataSource();
        }

        private void SetupSTRQViews()
        {
            STRQSoundsButton = new GroupBoxButton { Caption = "Sounds", Style = ButtonStyle.CheckButton, GroupIndex = 1, Checked = true };
            STRQRequestsButton = new GroupBoxButton { Caption = "Requests", Style = ButtonStyle.CheckButton, GroupIndex = 1 };
            STRQDataGP.CustomHeaderButtons.Add(STRQSoundsButton);
            STRQDataGP.CustomHeaderButtons.Add(STRQRequestsButton);
            STRQDataGP.CustomHeaderButtonsLocation = GroupElementLocation.AfterText;
            STRQDataGP.CustomButtonChecked += STRQView_Changed;

            STQRequestCommandColumn.ColumnEdit = CreateListEditor(STRQRequestGridControl, new List<ListItem>
            {
                new ListItem("Nothing", (int)STRQCommand.None),
                new ListItem("Play", (int)STRQCommand.Play),
                new ListItem("Stop", (int)STRQCommand.Stop),
                new ListItem("Pause", (int)STRQCommand.Pause),
                new ListItem("Random", (int)STRQCommand.Random),
                new ListItem("Fade in", (int)STRQCommand.FadeIn),
                new ListItem("Fade out", (int)STRQCommand.FadeOut),
                new ListItem("Fade to volume", (int)STRQCommand.FadeToVolume),
                new ListItem("Fade by volume", (int)STRQCommand.FadeByVolume),
                new ListItem("Fade to percentage", (int)STRQCommand.FadeToPercentage),
                new ListItem("Prepare", (int)STRQCommand.Prepare),
                new ListItem("Release", (int)STRQCommand.Release)
            });

            STRQSoundEditor = CreateListEditor(STRQRequestGridControl, new List<ListItem>());
            STQRequestSoundColumn.ColumnEdit = STRQSoundEditor;
        }

        private static RepositoryItemLookUpEdit CreateListEditor(GridControl Grid, List<ListItem> Items)
        {
            RepositoryItemLookUpEdit Editor = new RepositoryItemLookUpEdit();
            Editor.DataSource = Items;
            Editor.DisplayMember = "Text";
            Editor.ValueMember = "Value";
            Editor.Columns.Add(new LookUpColumnInfo("Text"));
            Editor.ShowHeader = false;
            Editor.ShowFooter = false;
            Editor.NullText = "";
            Editor.DropDownRows = 12;
            Editor.TextEditStyle = TextEditStyles.Standard;
            Editor.SearchMode = SearchMode.AutoFilter;
            Editor.PopupFilterMode = PopupFilterMode.Contains;
            Grid.RepositoryItems.Add(Editor);

            return Editor;
        }

        private void UpdateSTRQSoundList()
        {
            List<ListItem> Items = new List<ListItem> { new ListItem("None", -1) };
            Items.AddRange(STRQFile.STRQEntries.Select((x, i) => new ListItem($"{i} - {x.Name}", i)));
            STRQSoundEditor.DataSource = Items;
        }

        private void STRQView_Changed(object sender, BaseButtonEventArgs e)
        {
            STRQDataGridControl.Visible = STRQSoundsButton.Checked;
            STRQRequestGridControl.Visible = STRQRequestsButton.Checked;
        }

        private void RefreshSTRQGrids()
        {
            STRQDataGridControl.RefreshDataSource();
            STRQRequestGridControl.RefreshDataSource();
            UpdateSTRQSoundList();
        }

        private static void FocusLastRow(GridView View, GridColumn Column)
        {
            View.ClearSelection();
            View.FocusedRowHandle = View.GetRowHandle(View.DataRowCount - 1);
            View.FocusedColumn = Column;
            View.SelectCell(View.FocusedRowHandle, Column);
        }

        private bool CanEditSTRQRecords()
        {
            if (STRQFile == null)
            {
                XtraMessageBox.Show("There isn't any STQ file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            if (STRQFile.Requests == null)
            {
                XtraMessageBox.Show("Adding and removing records is only available for Resident Evil 5 STQ files.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            return true;
        }

        private void AddSTRQData_Click(object sender, EventArgs e)
        {
            if (!CanEditSTRQRecords())
                return;

            if (STRQSoundsButton.Checked)
            {
                AddSTRQSounds();
                return;
            }

            if (STRQHelper.AddRequest(STRQFile) == null)
            {
                XtraMessageBox.Show("This STQ file can't receive more requests.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            RefreshSTRQGrids();
            FocusLastRow(STRQRequestGridView, STQRequestSoundColumn);
        }

        private void AddSTRQSounds()
        {
            using (XtraOpenFileDialog OFD = new XtraOpenFileDialog())
            {
                OFD.Filter = "Sound Files (*.sngw;*.ogg)|*.sngw;*.ogg";
                OFD.Title = "Select the sounds to add to this STQ";
                OFD.Multiselect = true;

                if (!ShowFileDialog(OFD))
                    return;

                STRQEntry Focused = STRQGridView.GetFocusedRow() as STRQEntry ?? STRQFile.STRQEntries[STRQFile.STRQEntries.Count - 1];
                List<string> Errors = new List<string>();
                int Added = 0;

                foreach (string FilePath in OFD.FileNames)
                {
                    try
                    {
                        SoundInfo Info = SoundFormatHelper.GetSoundInfo(FilePath);
                        string GamePath = STRQHelper.GetGamePath(FilePath) ?? Focused.Path;

                        if (STRQHelper.AddEntry(STRQFile, GamePath, Path.GetFileNameWithoutExtension(FilePath), Info) == null)
                            Errors.Add($"{Path.GetFileName(FilePath)}: This sound is already in the STQ.");
                        else
                            Added++;
                    }
                    catch (MTFFormatException Ex)
                    {
                        Errors.Add(Ex.Message);
                    }
                }

                RefreshSTRQGrids();

                if (Added > 0)
                    FocusLastRow(STRQGridView, STQPathColumn);

                string Summary = $"{Added} sounds added and {Errors.Count} skipped. Check the Path column, then open Requests to choose which request plays each new sound. Remember to save the STQ file.";

                if (Errors.Count == 0)
                    XtraMessageBox.Show(Summary, "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    ShowSkippedFiles(Summary, Errors);
            }
        }

        private void RemoveSTRQData_Click(object sender, EventArgs e)
        {
            if (!CanEditSTRQRecords())
                return;

            if (STRQSoundsButton.Checked)
                RemoveSTRQSounds();
            else
                RemoveSTRQRequests();
        }

        private void RemoveSTRQSounds()
        {
            List<STRQEntry> Entries = STRQGridView.GetSelectedRows().Select(x => STRQGridView.GetRow(x)).OfType<STRQEntry>().Distinct().ToList();

            if (Entries.Count == 0)
                return;

            if (Entries.Count == STRQFile.STRQEntries.Count)
            {
                XtraMessageBox.Show("The STQ file needs at least one sound.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            int Used = STRQFile.Requests.Count(x => x.SoundIndex >= 0 && Entries.Contains(STRQFile.STRQEntries[x.SoundIndex]));

            if (XtraMessageBox.Show($"Remove {Entries.Count} sounds? {Used} requests that play them will become silent.", "Info", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;

            STRQHelper.RemoveEntries(STRQFile, Entries);
            RefreshSTRQGrids();
        }

        private void RemoveSTRQRequests()
        {
            List<STRQRequest> Requests = STRQRequestGridView.GetSelectedRows().Select(x => STRQRequestGridView.GetRow(x)).OfType<STRQRequest>().Distinct().ToList();

            if (Requests.Count == 0)
                return;

            if (XtraMessageBox.Show($"Remove {Requests.Count} requests? The ones in the middle of the list become silent instead, because the game finds requests by position.", "Info", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
                return;

            STRQHelper.RemoveRequests(STRQFile, Requests);
            RefreshSTRQGrids();
        }

        private void PlaySPACSound_Click(object sender, EventArgs e)
        {
            if (SPACFile == null || SPACDataGridView.FocusedRowHandle < 0)
                return;

            object Row = SPACDataGridView.GetRow(SPACDataGridView.FocusedRowHandle);

            SPACDataGridView.CloseEditor();

            TogglePlayback(Row, () =>
            {
                switch (Row)
                {
                    case FWSE FWSEFile:
                        return FWSEHelper.ConvertToWAVE(FWSEFile);
                    case XSEW XSEWFile:
                        return XSEWHelper.ConvertToWAVE(XSEWFile);
                    default:
                        return null;
                }
            });
        }

        private void ExtractSPACSound_Click(object sender, EventArgs e)
        {
            if (SPACFile == null || SPACDataGridView.FocusedRowHandle < 0)
                return;

            using (XtraSaveFileDialog SFD = new XtraSaveFileDialog())
            {
                switch (SPACFile.Version)
                {
                    case (int)SPACVersion.LostPlanet:
                    case (int)SPACVersion.RE5:

                        FWSE FWSEFile = SPACDataGridView.GetRow(SPACDataGridView.FocusedRowHandle) as FWSE;

                        SFD.Filter = "FWSE Files (*.fwse)|*.fwse|WAVE Files (*.wav)|*.wav";
                        SFD.Title = "Save FWSE / WAV";

                        if (ShowFileDialog(SFD))
                        {
                            switch (SFD.FilterIndex)
                            {
                                case 1:
                                    FWSEHelper.WriteFWSE(SFD.FileName, FWSEFile);
                                    XtraMessageBox.Show("FWSE file written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    break;
                                case 2:
                                    WAVEHelper.WriteWAVE(SFD.FileName, FWSEHelper.ConvertToWAVE(FWSEFile));
                                    XtraMessageBox.Show("WAVE file written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    break;
                            }
                        }

                        break;
                    case (int)SPACVersion.RE6:

                        XSEW XSEWFile = SPACDataGridView.GetRow(SPACDataGridView.FocusedRowHandle) as XSEW;

                        SFD.Filter = "XSEW Files (*.xsew)|*.xsew|WAVE Files (*.wav)|*.wav";
                        SFD.Title = "Save XSEW / WAV";

                        if (ShowFileDialog(SFD))
                        {
                            switch (SFD.FilterIndex)
                            {
                                case 1:
                                    XSEWHelper.WriteXSEW(SFD.FileName, XSEWFile);
                                    XtraMessageBox.Show("XSEW file written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    break;
                                case 2:
                                    WAVEHelper.WriteWAVE(SFD.FileName, XSEWHelper.ConvertToWAVE(XSEWFile));
                                    XtraMessageBox.Show("WAVE file written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                                    break;
                            }
                        }

                        break;
                }
            }

            SPACDataGridView.CloseEditor();
        }

        private void ReplaceSPACSound_Click(object sender, EventArgs e)
        {
            if (SPACFile == null || SPACDataGridView.FocusedRowHandle < 0)
                return;

            int Index;

            using (XtraOpenFileDialog OFD = new XtraOpenFileDialog())
            {
                switch (SPACFile.Version)
                {
                    case (int)SPACVersion.LostPlanet:
                    case (int)SPACVersion.RE5:

                        FWSE FocusedFWSEFile = SPACDataGridView.GetRow(SPACDataGridView.FocusedRowHandle) as FWSE;
                        Index = FocusedFWSEFile.Index;

                        OFD.Filter = "All Files|*.*|FWSE Files (*.fwse)|*.fwse|WAVE Files (*.wav)|*.wav";
                        OFD.Title = "Select a FWSE or a WAV file";

                        if (ShowFileDialog(OFD))
                        {
                            string Format = "";

                            using (FileStream FS = new FileStream(OFD.FileName, FileMode.Open, FileAccess.Read))
                            {
                                using (BinaryReader BR = new BinaryReader(FS))
                                {
                                    if (FS.Length < 4)
                                    {
                                        XtraMessageBox.Show("The file stream is too short to be a FWSE or a WAVE file.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                        break;
                                    }

                                    for (int i = 0; i < 4; i++)
                                        Format += (char)BR.ReadByte();
                                }
                            }

                            if (Format == "RIFF")
                            {
                                WAVE WAVEFile = ReadFile(() => WAVEHelper.ReadWAVE(OFD.FileName));

                                if (WAVEFile == null)
                                    break;

                                if (WAVEFile.NumChannels != 1)
                                {
                                    XtraMessageBox.Show("The selected WAVE file must be mono (1 channel).", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    break;
                                }

                                FWSE FWSEFile = FWSEHelper.ConvertToFWSE(WAVEFile, FocusedFWSEFile);
                                SPACHelper.ReplaceSPACSound(SPACFile, FWSEFile, Index);
                            }
                            else if (Format == "FWSE")
                            {
                                FWSE FWSEFile = ReadFile(() => FWSEHelper.ReadFWSE(OFD.FileName, Index));

                                if (FWSEFile == null)
                                    break;

                                SPACHelper.ReplaceSPACSound(SPACFile, FWSEFile, Index);
                            }
                            else
                            {
                                XtraMessageBox.Show("Invalid file selected, please refer to a valid FWSE or WAVE file.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                break;
                            }

                            SPACDataGridControl.RefreshDataSource();
                            XtraMessageBox.Show($"File {Index}.FWSE sucessfully replaced!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }

                        break;
                    case (int)SPACVersion.RE6:

                        XSEW FocusedXSEWFile = SPACDataGridView.GetRow(SPACDataGridView.FocusedRowHandle) as XSEW;
                        Index = FocusedXSEWFile.Index;

                        OFD.Filter = "All Files|*.*|XSEW Files (*.xsew)|*.xsew|WAVE Files (*.wav)|*.wav";
                        OFD.Title = "Select a XSEW or a WAV file";

                        if (ShowFileDialog(OFD))
                        {
                            if (WAVEHelper.ValidadeWAVEFile(OFD.FileName))
                            {
                                WAVE WAVEFile = ReadFile(() => WAVEHelper.ReadWAVE(OFD.FileName));

                                if (WAVEFile == null)
                                    break;

                                if (WAVEFile.NumChannels != 1)
                                {
                                    XtraMessageBox.Show("The selected WAVE file must be mono (1 channel).", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    break;
                                }

                                XSEW XSEWFile = XSEWHelper.ConvertToXSEW(WAVEFile, Index, XSEWHelper.GetLoopStart(SPACFile.XSEWFiles[Index]), XSEWHelper.GetLoopEnd(SPACFile.XSEWFiles[Index]));
                                SPACHelper.ReplaceSPACSound(SPACFile, XSEWFile, Index);
                            }
                            else if (XSEWHelper.ValidadeXSEWFile(OFD.FileName))
                            {
                                XSEW XSEWFile = ReadFile(() => XSEWHelper.ReadXSEW(OFD.FileName, Index));

                                if (XSEWFile == null)
                                    break;

                                if (XSEWFile.NumChannels != 1)
                                {
                                    XtraMessageBox.Show("The selected XSEW file must be mono (1 channel).", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                    break;
                                }

                                SPACHelper.ReplaceSPACSound(SPACFile, XSEWFile, Index);
                            }
                            else
                            {
                                XtraMessageBox.Show("Invalid file selected, please refer to a valid XSEW or WAVE file.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                break;
                            }

                            SPACDataGridControl.RefreshDataSource();
                            XtraMessageBox.Show($"File {Index}.xsew sucessfully replaced!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }

                        break;
                }
            }

            SPACDataGridView.CloseEditor();
        }

        private async void ExtractSPACData_Click(object sender, EventArgs e)
        {
            if (SPACFile == null)
            {
                XtraMessageBox.Show("There isn't any SPC file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            using (XtraFolderBrowserDialog FBD = CreateFolderDialog("Select the folder to extract the sounds to"))
            {
                if (ShowFolderDialog(FBD))
                {
                    string BasePath = FBD.SelectedPath + @"\";

                    switch (SPACFile.Version)
                    {
                        case (int)SPACVersion.LostPlanet:
                        case (int)SPACVersion.RE5:
                            if (ExtractSPACDecodedCheckEdit.Checked)
                            {
                                if (await RunBatch("Extracting", SPACFile.FWSEFiles.Count, i => WAVEHelper.WriteWAVE($"{BasePath}{SPACFile.FWSEFiles[i].Index}.wav", FWSEHelper.ConvertToWAVE(SPACFile.FWSEFiles[i]))))
                                    XtraMessageBox.Show("WAVE files written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            else
                            {
                                if (await RunBatch("Extracting", SPACFile.FWSEFiles.Count, i => FWSEHelper.WriteFWSE($"{BasePath}{SPACFile.FWSEFiles[i].Index}.fwse", SPACFile.FWSEFiles[i])))
                                    XtraMessageBox.Show("FWSE files written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            break;
                        case (int)SPACVersion.RE6:
                            if (ExtractSPACDecodedCheckEdit.Checked)
                            {
                                if (await RunBatch("Extracting", SPACFile.XSEWFiles.Count, i => WAVEHelper.WriteWAVE($"{BasePath}{SPACFile.XSEWFiles[i].Index}.wav", XSEWHelper.ConvertToWAVE(SPACFile.XSEWFiles[i]))))
                                    XtraMessageBox.Show("WAVE files written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            else
                            {
                                if (await RunBatch("Extracting", SPACFile.XSEWFiles.Count, i => XSEWHelper.WriteXSEW($"{BasePath}{SPACFile.XSEWFiles[i].Index}.xsew", SPACFile.XSEWFiles[i])))
                                    XtraMessageBox.Show("XSEW files written sucessfully!", "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            break;
                    }
                }
            }
        }

        private async void ReplaceSPACData_Click(object sender, EventArgs e)
        {
            if (SPACFile == null)
            {
                XtraMessageBox.Show("There isn't any SPC file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            bool IsXSEWContainer = SPACFile.Version == (int)SPACVersion.RE6;
            string ContainerFormat = IsXSEWContainer ? SoundFormatHelper.XSEW : SoundFormatHelper.FWSE;
            int SoundCount = SPACFile.Sounds;

            using (XtraOpenFileDialog OFD = new XtraOpenFileDialog())
            {
                OFD.Filter = IsXSEWContainer ? "XSEW/WAVE Files (*.xsew;*.wav)|*.xsew;*.wav|All Files|*.*" : "FWSE/WAVE Files (*.fwse;*.wav)|*.fwse;*.wav|All Files|*.*";
                OFD.Title = IsXSEWContainer ? "Select one or more XSEW or WAVE files" : "Select one or more FWSE or WAVE files";
                OFD.Multiselect = true;

                if (!ShowFileDialog(OFD))
                    return;

                string[] FileNames = OFD.FileNames;
                object[] Replacements = new object[FileNames.Length];
                int[] Indexes = new int[FileNames.Length];
                List<string> Errors = new List<string>();

                bool Completed = await RunBatch("Reading", FileNames.Length, i =>
                {
                    string FileName = Path.GetFileName(FileNames[i]);

                    if (!int.TryParse(Path.GetFileNameWithoutExtension(FileNames[i]), out int Index) || Index < 0 || Index >= SoundCount)
                    {
                        Errors.Add($"Skipping file {FileName}: The file must be named after a valid index.");
                        return;
                    }

                    try
                    {
                        string Format = SoundFormatHelper.DetectFormat(FileNames[i], out string Error);

                        if (Format == null)
                        {
                            Errors.Add(Error);
                            return;
                        }

                        if (Format != ContainerFormat && Format != SoundFormatHelper.WAVE)
                        {
                            Errors.Add($"Skipping file {FileName}: Incorrect file format selected, please refer to a valid {ContainerFormat} or WAVE file.");
                            return;
                        }

                        object SoundFile = SoundFormatHelper.ReadSoundFile(FileNames[i], Format, Index);

                        if (SoundFile is WAVE WAVEFile && WAVEFile.NumChannels != 1 || SoundFile is XSEW XSEWFile && XSEWFile.NumChannels != 1)
                        {
                            Errors.Add($"Skipping file {FileName}: The file must be mono (1 channel).");
                            return;
                        }

                        if (SoundFile is WAVE MonoWAVE)
                            SoundFile = IsXSEWContainer ? (object)XSEWHelper.ConvertToXSEW(MonoWAVE, Index, XSEWHelper.GetLoopStart(SPACFile.XSEWFiles[Index]), XSEWHelper.GetLoopEnd(SPACFile.XSEWFiles[Index])) : FWSEHelper.ConvertToFWSE(MonoWAVE, SPACFile.FWSEFiles[Index]);

                        Indexes[i] = Index;
                        Replacements[i] = SoundFile;
                    }
                    catch (MTFFormatException Ex)
                    {
                        Errors.Add(Ex.Message);
                    }
                });

                if (!Completed)
                    return;

                int Replaced = 0;

                for (int i = 0; i < FileNames.Length; i++)
                {
                    if (Replacements[i] == null)
                        continue;

                    SPACHelper.ReplaceSPACSound(SPACFile, Replacements[i], Indexes[i]);
                    Replaced++;
                }

                SPACDataGridControl.RefreshDataSource();

                string Summary = $"Task completed with a total of {Errors.Count} files skipped and a total of {Replaced} files replaced.";

                if (Errors.Count == 0)
                    XtraMessageBox.Show(Summary, "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                else
                    ShowSkippedFiles(Summary, Errors);
            }
        }

        private static SCGI CreateSCGI(string FilePath, string Format, int Index)
        {
            SCGI SCGIFile = new SCGI();
            SCGIFile.SoundFile = SoundFormatHelper.ReadSoundFile(FilePath, Format, Index);
            SCGIFile.Format = Format;
            SCGIFile.FileName = Path.GetFileNameWithoutExtension(FilePath);

            switch (SCGIFile.SoundFile)
            {
                case FWSE FWSEFile:
                    SCGIFile.DurationSpan = FWSEFile.DurationSpan;
                    SCGIFile.BitsPerSample = FWSEFile.BitsPerSample;
                    SCGIFile.NumChannels = FWSEFile.NumChannels;
                    SCGIFile.Samples = FWSEFile.Samples;
                    SCGIFile.SampleRate = FWSEFile.SampleRate;
                    SCGIFile.LoopStart = FWSEHelper.HasLoop(FWSEFile) ? FWSEHelper.GetLoopStart(FWSEFile) : -1;
                    SCGIFile.LoopEnd = FWSEHelper.HasLoop(FWSEFile) ? FWSEHelper.GetLoopEnd(FWSEFile) : -1;
                    break;
                case XSEW XSEWFile:
                    SCGIFile.DurationSpan = XSEWFile.DurationSpan;
                    SCGIFile.BitsPerSample = XSEWFile.BitsPerSample;
                    SCGIFile.NumChannels = XSEWFile.NumChannels;
                    SCGIFile.Samples = XSEWFile.Samples;
                    SCGIFile.SampleRate = (int)XSEWFile.SampleRate;
                    SCGIFile.LoopStart = XSEWHelper.GetLoopStart(XSEWFile);
                    SCGIFile.LoopEnd = XSEWHelper.GetLoopEnd(XSEWFile);
                    break;
                case MCA3DS MCAFile:
                    SCGIFile.DurationSpan = MCAFile.DurationSpan;
                    SCGIFile.BitsPerSample = 16;
                    SCGIFile.NumChannels = MCAFile.NumChannels;
                    SCGIFile.Samples = MCAFile.Samples;
                    SCGIFile.SampleRate = MCAFile.SampleRate;
                    SCGIFile.LoopStart = MCAFile.LoopStart;
                    SCGIFile.LoopEnd = MCAFile.LoopEnd;
                    break;
                case WAVE WAVEFile:
                    SCGIFile.DurationSpan = TimeSpan.FromSeconds((double)WAVEFile.Subchunk2Size / WAVEFile.ByteRate);
                    SCGIFile.BitsPerSample = WAVEFile.BitsPerSample;
                    SCGIFile.NumChannels = WAVEFile.NumChannels;
                    SCGIFile.Samples = (int)(WAVEFile.Subchunk2Size / WAVEFile.BlockAlign);
                    SCGIFile.SampleRate = (int)WAVEFile.SampleRate;
                    break;
            }

            return SCGIFile;
        }

        private static void ShowSkippedFiles(string Summary, List<string> Errors)
        {
            if (Errors.Count == 0)
                return;

            string Details = string.Join(Environment.NewLine, Errors.Take(15));

            if (Errors.Count > 15)
                Details += $"{Environment.NewLine}... and {Errors.Count - 15} more.";

            XtraMessageBox.Show($"{Summary}{Environment.NewLine}{Environment.NewLine}{Details}", "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void LoadFiles_Click(object sender, EventArgs e)
        {
            using (XtraOpenFileDialog OFD = new XtraOpenFileDialog())
            {
                OFD.Filter = "Sound Files (*.fwse;*.xsew;*.mca;*.wav;*.724DF879)|*.fwse;*.xsew;*.mca;*.wav;*.724DF879|All Files|*.*";
                OFD.Title = "Select one or more FWSE/XSEW/MADP/WAVE file";
                OFD.Multiselect = true;

                if (ShowFileDialog(OFD))
                    LoadSoundFiles(OFD.FileNames);
            }
        }

        private void SoundGrid_DragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        private void SoundGrid_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] FileNames && FileNames.Length > 0)
                LoadSoundFiles(FileNames.Where(File.Exists).ToArray());
        }

        private async void LoadSoundFiles(string[] FileNames)
        {
            SCGI[] LoadedFiles = new SCGI[FileNames.Length];
            List<string> Errors = new List<string>();

            await RunBatch("Loading", FileNames.Length, i =>
            {
                try
                {
                    string Format = SoundFormatHelper.DetectFormat(FileNames[i], out string Error);

                    if (Format == null)
                        Errors.Add(Error);
                    else
                        LoadedFiles[i] = CreateSCGI(FileNames[i], Format, i);
                }
                catch (MTFFormatException Ex)
                {
                    Errors.Add(Ex.Message);
                }
            });

            ToConvertFiles = LoadedFiles.Where(x => x != null).ToList();

            ShowSkippedFiles($"{Errors.Count} of {FileNames.Length} files could not be loaded:", Errors);

            if (ToConvertFiles.Count == 0)
            {
                ClearFiles_Click(null, null);
                return;
            }

            SoundDataGridControl.DataSource = ToConvertFiles;
            ConversionType_IndexChanged(null, null);
        }

        private void ClearFiles_Click(object sender, EventArgs e)
        {
            if (ToConvertFiles == null)
            {
                XtraMessageBox.Show("There isn't any sound file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            StopPlayback();

            ToConvertFiles = null;
            SoundConversionTextEdit.Text = "No sound file loaded.";
            SoundDataGridControl.DataSource = null;

            ConversionTypeComboBox.Properties.Items.Clear();
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: WAVE", "WAVE"));
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: FWSE", "FWSE"));
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: XSEW", "XSEW"));
            ConversionTypeComboBox.Properties.Items.Add(new ListItem("Save as: MADP", "MCA"));
            ConversionTypeComboBox.SelectedIndex = 0;
        }

        private async void SaveFiles_Click(object sender, EventArgs e)
        {
            if (ToConvertFiles == null)
            {
                XtraMessageBox.Show("There isn't any sound file loaded.", "Ops!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            var FilesToIgnore = new List<SCGI>();

            string ConversionType = (ConversionTypeComboBox.SelectedItem as ListItem).SValue;
            int SampleRate = (SampleRateComboBox.SelectedItem as ListItem).Value;
            int Channels = (ChannelsComboBox.SelectedItem as ListItem).Value;

            switch (ConversionType)
            {
                case "FWSE":
                    if (Channels != 1 && ToConvertFiles.Any(x => (Channels > 0 ? Channels : x.NumChannels) != 1))
                    {
                        XtraMessageBox.Show("There are files in the list that contains more than 1 channel (Stereo), those files will be skipped. FWSE files can only be mono, select \"Mono\" to convert them.", "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        FilesToIgnore = ToConvertFiles.Where(x => (Channels > 0 ? Channels : x.NumChannels) != 1).ToList();
                    }

                    break;
            }

            ILookup<string, string> Templates = null;

            if (ConversionType == "MCA")
            {
                DialogResult UseTemplates = XtraMessageBox.Show("Use the original .mca files as templates?\n\nYes: each file uses the original .mca with the same name from a folder you choose, keeping its version (v3/v4/v5) and game data. Required for Monster Hunter Generations, Monster Hunter 3 Ultimate and EX Troopers.\nNo: save as MADP v3 (RE The Mercenaries 3D).", "Info", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);

                if (UseTemplates == DialogResult.Cancel)
                    return;

                if (UseTemplates == DialogResult.Yes)
                {
                    using (XtraFolderBrowserDialog TemplateFBD = CreateFolderDialog("Select the folder with the original .mca files (subfolders are searched too)"))
                    {
                        if (!ShowFolderDialog(TemplateFBD))
                            return;

                        string TemplateFolder = TemplateFBD.SelectedPath;

                        if (!await RunBatch("Indexing", 1, i => Templates = Directory.EnumerateFiles(TemplateFolder, "*.mca", SearchOption.AllDirectories).ToLookup(x => Path.GetFileNameWithoutExtension(x), StringComparer.OrdinalIgnoreCase)))
                            return;
                    }
                }
            }

            using (XtraFolderBrowserDialog FBD = CreateFolderDialog("Select the output folder"))
            {
                if (ShowFolderDialog(FBD))
                {
                    string BasePath = FBD.SelectedPath + @"\";

                    List<SCGI> FilesToConvert = ToConvertFiles.Where(x => !FilesToIgnore.Contains(x)).ToList();
                    List<string> Errors = new List<string>();

                    int Skipped = 0;

                    bool Completed = await RunBatch("Converting", FilesToConvert.Count, i =>
                    {
                        try
                        {
                            Skipped += ConvertSoundFile(FilesToConvert[i], ConversionType, BasePath, Templates, (uint)SampleRate, Channels) ? 0 : 1;
                        }
                        catch (MTFFormatException Ex)
                        {
                            Errors.Add(Ex.Message);
                        }
                    });

                    if (!Completed)
                        return;

                    string Summary = Skipped == 0 ? "Files converted successfully." : $"Files converted successfully. {Skipped} files were already in the target format and were skipped.";

                    if (Errors.Count == 0)
                        XtraMessageBox.Show(Summary, "Done!", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else
                        ShowSkippedFiles($"{Summary} {Errors.Count} files could not be converted:", Errors);
                }
            }
        }

        private static WAVE GetSourceWAVE(SCGI SCGIFile)
        {
            switch (SCGIFile.Format)
            {
                case "WAVE":
                    return (WAVE)SCGIFile.SoundFile;
                case "FWSE":
                    return FWSEHelper.ConvertToWAVE((FWSE)SCGIFile.SoundFile);
                case "XSEW":
                    return XSEWHelper.ConvertToWAVE((XSEW)SCGIFile.SoundFile);
                case "MADP":
                    return MCA3DSHelper.ConvertToWAVE((MCA3DS)SCGIFile.SoundFile);
                default:
                    return null;
            }
        }

        private static bool ConvertSoundFile(SCGI SCGIFile, string ConversionType, string BasePath, ILookup<string, string> Templates, uint SampleRate, int Channels)
        {
            string TargetFormat = ConversionType == "MCA" ? "MADP" : ConversionType;
            bool ChangesFormat = SampleRate > 0 && SampleRate != SCGIFile.SampleRate || Channels > 0 && Channels != SCGIFile.NumChannels;

            if (SCGIFile.Format == TargetFormat && !ChangesFormat)
                return false;

            WAVE SourceWAVE = GetSourceWAVE(SCGIFile);

            if (SourceWAVE == null)
                return false;

            uint SourceRate = SourceWAVE.SampleRate;
            SourceWAVE = WAVEHelper.ConvertFormat(SourceWAVE, SampleRate, Channels);

            int LoopStart = WAVEHelper.ConvertSamplePosition(SCGIFile.LoopStart, SourceRate, SourceWAVE.SampleRate);
            int LoopEnd = WAVEHelper.ConvertSamplePosition(SCGIFile.LoopEnd, SourceRate, SourceWAVE.SampleRate);

            switch (ConversionType)
            {
                case "WAVE":
                    WAVEHelper.WriteWAVE($"{BasePath}{SCGIFile.FileName}.wav", SourceWAVE);
                    break;
                case "FWSE":
                    FWSEHelper.WriteFWSE($"{BasePath}{SCGIFile.FileName}.fwse", FWSEHelper.ConvertToFWSE(SourceWAVE));
                    break;
                case "XSEW":
                    XSEWHelper.WriteXSEW($"{BasePath}{SCGIFile.FileName}.xsew", XSEWHelper.ConvertToXSEW(SourceWAVE, 0, LoopStart, LoopEnd));
                    break;
                case "MCA":
                    MCA3DS Template = null;

                    if (Templates != null)
                    {
                        string TemplatePath = Templates[SCGIFile.FileName].FirstOrDefault();

                        if (TemplatePath == null)
                            throw new MTFFormatException($"Skipping {SCGIFile.FileName}: There isn't any original {SCGIFile.FileName}.mca in the template folder.");

                        Template = MCA3DSHelper.ReadMCA(TemplatePath);

                        if (LoopStart < 0 && LoopEnd < 0)
                        {
                            LoopStart = WAVEHelper.ConvertSamplePosition(Template.LoopStart, (uint)Template.SampleRate, SourceWAVE.SampleRate);
                            LoopEnd = WAVEHelper.ConvertSamplePosition(Template.LoopEnd, (uint)Template.SampleRate, SourceWAVE.SampleRate);
                        }
                    }

                    MCA3DSHelper.WriteMCA($"{BasePath}{SCGIFile.FileName}.mca", MCA3DSHelper.ConvertToMCA(SourceWAVE, Template, LoopStart, LoopEnd));
                    break;
            }

            return true;
        }

        private void ConversionType_IndexChanged(object sender, EventArgs e)
        {
            if (ToConvertFiles == null)
            {
                SoundConversionTextEdit.Text = "No sound file loaded.";
                return;
            }

            string ConversionType = (ConversionTypeComboBox.SelectedItem as ListItem).SValue;
            string SampleRate = SampleRateComboBox.SelectedIndex > 0 ? $" {(SampleRateComboBox.SelectedItem as ListItem).Text}" : "";
            string Channels = ChannelsComboBox.SelectedIndex > 0 ? $" {(ChannelsComboBox.SelectedItem as ListItem).Text}" : "";
            SoundConversionTextEdit.Text = $"Convert {ToConvertFiles.Count} files to: {ConversionType}{SampleRate}{Channels}";
        }

        private void PlaySoundFile_Click(object sender, EventArgs e)
        {
            if (ToConvertFiles == null || SoundGridView.FocusedRowHandle < 0)
                return;

            SCGI SCGIFile = SoundGridView.GetRow(SoundGridView.FocusedRowHandle) as SCGI;

            SoundGridView.CloseEditor();

            TogglePlayback(SCGIFile, () => GetSourceWAVE(SCGIFile));
        }

        private void RemoveSoundFile_Click(object sender, EventArgs e)
        {
            if (ToConvertFiles == null || SoundGridView.FocusedRowHandle < 0)
                return;

            SCGI SCGIFile = SoundGridView.GetRow(SoundGridView.FocusedRowHandle) as SCGI;
            if (SCGIFile == Player.Source)
                StopPlayback();

            ToConvertFiles.Remove(SCGIFile);

            if (ToConvertFiles.Count == 0)
                ClearFiles_Click(null, null);
            else
                SoundDataGridControl.RefreshDataSource();
        }
    }
}
