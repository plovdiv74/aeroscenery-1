using AeroScenery.AFS2;
using AeroScenery.Common;
using AeroScenery.Controls;
using AeroScenery.Data;
using AeroScenery.Data.Mappers;
using AeroScenery.Data.Models;
using AeroScenery.FileManagement;
using AeroScenery.UI;
using GMap.NET;
using GMap.NET.MapProviders;
using GMap.NET.WindowsForms;
using log4net;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AeroScenery
{
    public partial class MainForm : Form
    {
        public event EventHandler StartStopClicked;
        public event EventHandler<string> ResetGridSquare;
        public Dictionary<string, GridSquareViewModel> SelectedAFS2GridSquares;
        public Dictionary<string, GridSquareViewModel> DownloadedAFS2GridSquares;
        public AFS2GridSquare SelectedAFS2GridSquare;

        private AFS2Grid afs2Grid;
        private List<DownloadThreadProgressControl> downloadThreadProgressControls;
        private AeroScenery.Common.Point mapMouseDownLocation;
        private IDataRepository dataRepository;
        private GridSquareMapper gridSquareMapper;
        private GMapOverlay activeGridSquareOverlay;
        private bool actionsRunning;
        private readonly ILog log = LogManager.GetLogger("AeroScenery");
        private GMapControlManager gMapControlManager;

        // Airport related

        private SceneryInstaller sceneryInstaller;
        private FileManager fileManager;

        // Whether we have finished initially updating the UI with settings
        // We can therefore ignore control events until this is true
        private bool uiSetFromSettings;

        private int afsGridSquareSelectionSize;

        // Whether the user should be shown a dialog about how changing the selection size
        // removes any current selections.
        private bool shownSelectionSizeChangeInfo;

        private List<AFSLevel> afsLevels;

        private bool processCheckBoxListEvents;

        public MainForm()
        {
            InitializeComponent();

            afs2Grid = new AFS2Grid();
            gridSquareMapper = new GridSquareMapper();
            gMapControlManager = new GMapControlManager();
            sceneryInstaller = new SceneryInstaller();
            fileManager = new FileManager();

            actionsRunning = false;

            mainMap.MinZoom = 2;
            mainMap.MaxZoom = 23;
            mainMap.DragButton = MouseButtons.Left;
            mainMap.IgnoreMarkerOnMouseWheel = true;

            SelectedAFS2GridSquares = new Dictionary<string, GridSquareViewModel>();
            DownloadedAFS2GridSquares = new Dictionary<string, GridSquareViewModel>();

            downloadThreadProgressControls = new List<DownloadThreadProgressControl>();
            uiSetFromSettings = false;

            afsGridSquareSelectionSize = 9;
            gridSquareSelectionSizeToolstripCombo.SelectedIndex = 0;

            // TODO - Make this dynamic
            downloadThreadProgressControls.Add(downloadThreadProgress1);
            downloadThreadProgressControls.Add(downloadThreadProgress2);
            downloadThreadProgressControls.Add(downloadThreadProgress3);
            downloadThreadProgressControls.Add(downloadThreadProgress4);

            downloadThreadProgress1.SetDownloadThreadNumber(1);
            downloadThreadProgress2.SetDownloadThreadNumber(2);
            downloadThreadProgress3.SetDownloadThreadNumber(3);
            downloadThreadProgress4.SetDownloadThreadNumber(4);

            gridSquareLabel.Text = "";

            gMapControlManager.GMapControl = mainMap;

            shownSelectionSizeChangeInfo = true;
        }

        public void Initialize()
        {
            // Initialize the AFS Levels CheckBoxLists
            afsLevels = new List<AFSLevel>();
            afsLevels.Add(new AFSLevel("Level 9", 9));
            afsLevels.Add(new AFSLevel("Level 10", 10));
            afsLevels.Add(new AFSLevel("Level 11", 11));
            afsLevels.Add(new AFSLevel("Level 12", 12));
            afsLevels.Add(new AFSLevel("Level 13", 13));
            afsLevels.Add(new AFSLevel("Level 14", 14));
            afsLevels.Add(new AFSLevel("Level 15", 15));

            // Items, not DataSource: CheckedListBox doesn't support data binding, and setting DataSource throws a
            // NullReferenceException inside CheckedListBox.RefreshItems (it restores check states of items that
            // didn't exist yet). WinForms catches it, but the debugger breaks on it at every start.
            afsLevelsCheckBoxList.DisplayMember = "Name";
            afsLevelsCheckBoxList.Items.AddRange(afsLevels.ToArray());
            afsLevelsCheckBoxList.ClearSelected();

            UpdateUIFromSettings();

            dataRepository = new SqlLiteDataRepository();
            dataRepository.Settings = AeroSceneryManager.Instance.Settings;

            LoadDownloadedGridSquares();

            versionToolStripLabel.Text = "v" + AeroSceneryManager.Instance.Version;

            processCheckBoxListEvents = true;

        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            TextBoxAppender.ConfigureTextBoxAppender(logTextBox);

            log.Info(String.Format("AeroScenery v{0} Started", AeroSceneryManager.Instance.Version));
        }



        public void UpdateUIFromSettings()
        {
            log.Info("Updating UI from settings");
            var settings = AeroSceneryManager.Instance.Settings;

            // Orthophoto Source
            switch (settings.OrthophotoSource)
            {
                case OrthoPhotoSources.OrthophotoSource.Bing:
                    imageSourceComboBox.SelectedIndex = 0;
                    break;
                case OrthoPhotoSources.OrthophotoSource.Google:
                    imageSourceComboBox.SelectedIndex = 1;
                    break;
                case OrthoPhotoSources.OrthophotoSource.USGS:
                    imageSourceComboBox.SelectedIndex = 2;
                    break;
            }

            // Zoom Level
            zoomLevelTrackBar.Value = settings.ZoomLevel.Value;
            setZoomLevelLabelText();

            // AFS Levels To Generate
            for (int i = 0; i < afsLevelsCheckBoxList.Items.Count; i++)
            {
                AFSLevel level = (AFSLevel)afsLevelsCheckBoxList.Items[i];

                if (settings.AFSLevelsToGenerate.Contains(level.Level))
                {
                    level.IsChecked = true;
                    afsLevelsCheckBoxList.SetItemChecked(i, level.IsChecked);
                }

            }

            // Action set
            switch (settings.ActionSet)
            {
                case Common.ActionSet.Custom:
                    actionSetComboBox.SelectedIndex = 1;
                    SetCustomActions();
                    break;
                case Common.ActionSet.Default:
                    actionSetComboBox.SelectedIndex = 0;
                    SetDefaultActions();
                    break;
            }

            // Map stuff
            mainMap.MapProvider = GMapProviderHelper.GetGMapProvider(settings.MapControlLastMapType);
            if (settings.MapControlLastZoomLevel.HasValue && settings.MapControlLastZoomLevel > 1)
            {
                mainMap.Zoom = settings.MapControlLastZoomLevel.Value;
            }
            else
            {
                mainMap.Zoom = 5;
            }

            if (settings.MapControlLastX.HasValue && settings.MapControlLastY.HasValue)
            {
                mainMap.Position = new PointLatLng(settings.MapControlLastX.Value, settings.MapControlLastY.Value);
            }

            uiSetFromSettings = true;

        }

        private void SetDefaultActions()
        {
            // Download, write the AFS4 tiles and install them.
            downloadImageTileCheckBox.Checked = true;
            writeTtcFilesCheckBox.Checked = true;
            writeTthFilesCheckBox.Checked = true;
            installSceneryIntoAFSCheckBox.Checked = true;

            downloadImageTileCheckBox.Enabled = false;
            writeTtcFilesCheckBox.Enabled = false;
            writeTthFilesCheckBox.Enabled = false;
            installSceneryIntoAFSCheckBox.Enabled = false;
        }

        private void SetCustomActions()
        {
            var settings = AeroSceneryManager.Instance.Settings;
            // Actions
            downloadImageTileCheckBox.Checked = settings.DownloadImageTiles.Value;
            writeTtcFilesCheckBox.Checked = settings.WriteTtcFiles.Value;
            writeTthFilesCheckBox.Checked = settings.WriteTthFiles.Value;
            installSceneryIntoAFSCheckBox.Checked = settings.InstallScenery.Value;

            downloadImageTileCheckBox.Enabled = true;
            writeTtcFilesCheckBox.Enabled = true;
            writeTthFilesCheckBox.Enabled = true;
            installSceneryIntoAFSCheckBox.Enabled = true;
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            mainMap.Manager.CancelTileCaching();
            mainMap.Dispose();

            AeroSceneryManager.Instance.SaveSettings();
        }

        private void ButtonStart_Click(object sender, EventArgs e)
        {
            // Are we currently running actions
            if (ActionsRunning)
            {
                // Stop
                mainTabControl.SelectedIndex = 0;
                ActionsRunning = false;
                ResetProgress();
                UnlockUI();
            }
            else
            {
                // Start
                mainTabControl.SelectedIndex = 1;
                ActionsRunning = true;
                LockUI();
            }


            StartStopClicked(this, e);
        }

        private void LockUI()
        {
            imageSourceComboBox.Enabled = false;
            zoomLevelTrackBar.Enabled = false;
            autoSelectAFSLevelsButton.Enabled = false;
            afsLevelsCheckBoxList.Enabled = false;
            actionSetComboBox.Enabled = false;
            shutdownCheckbox.Enabled = false;

            downloadImageTileCheckBox.Enabled = false;
            writeTtcFilesCheckBox.Enabled = false;
            writeTthFilesCheckBox.Enabled = false;
            installSceneryIntoAFSCheckBox.Enabled = false;
        }

        private void UnlockUI()
        {
            imageSourceComboBox.Enabled = true;
            zoomLevelTrackBar.Enabled = true;
            autoSelectAFSLevelsButton.Enabled = true;
            afsLevelsCheckBoxList.Enabled = true;
            actionSetComboBox.Enabled = true;
            //this.shutdownCheckbox.Enabled = true;

            // Only re-enable these if run custom actions is selected
            if(AeroSceneryManager.Instance.Settings.ActionSet == ActionSet.Custom)
            {
                downloadImageTileCheckBox.Enabled = true;
                writeTtcFilesCheckBox.Enabled = true;
                writeTthFilesCheckBox.Enabled = true;
                installSceneryIntoAFSCheckBox.Enabled = true;
            }
        }

        private void ResetProgress()
        {
            downloadThreadProgress1.Reset();
            downloadThreadProgress2.Reset();
            downloadThreadProgress3.Reset();
            downloadThreadProgress4.Reset();
            currentActionProgressBar.Value = 0;
        }

        public DownloadThreadProgressControl GetDownloadThreadProgressControl(int downloadThread)
        {
            if (downloadThread < downloadThreadProgressControls.Count)
            {
                return downloadThreadProgressControls[downloadThread];
            }

            return null;
        }

        private void SelectAFSGridSquare(int x, int y)
        {
            double lat = mainMap.FromLocalToLatLng(x, y).Lat;
            double lon = mainMap.FromLocalToLatLng(x, y).Lng;

            // Get the grid square for this lat and lon
            var gridSquare = afs2Grid.GetGridSquareAtLatLon(lat, lon, afsGridSquareSelectionSize);

            gridSquareLabel.Text = gridSquare.Name;

            // Set the map overlay of any previously selected grid square to visisble
            if (SelectedAFS2GridSquare != null)
            {
                if (SelectedAFS2GridSquares.ContainsKey(SelectedAFS2GridSquare.Name))
                {
                    var previouslySelectedGridSquare = SelectedAFS2GridSquares[SelectedAFS2GridSquare.Name];
                    previouslySelectedGridSquare.GMapOverlay.IsVisibile = true;
                }

            }

            // Clear the previous active overlay
            if (activeGridSquareOverlay != null)
            {
                activeGridSquareOverlay.Clear();
                activeGridSquareOverlay.Dispose();
                activeGridSquareOverlay = null;
            }


            // Is this a grid square that is already selected
            if (!SelectedAFS2GridSquares.ContainsKey(gridSquare.Name))
            {
                // Add the selected map overlay but make it invislbe for now
                var selectedGridSquare = gMapControlManager.DrawGridSquare(gridSquare, GridSquareDisplayType.Selected);
                selectedGridSquare.IsVisibile = false;

                // Add the AFS2 Grid Squrea and the GMapOverlay to the selected grid squares dictionary
                var gridSquareViewModel = new GridSquareViewModel();
                gridSquareViewModel.GMapOverlay = selectedGridSquare;
                gridSquareViewModel.AFS2GridSquare = gridSquare;

                SelectedAFS2GridSquares.Add(gridSquare.Name, gridSquareViewModel);

                // Create the active grid square map overlay, let it be visible
                activeGridSquareOverlay = gMapControlManager.DrawGridSquare(gridSquare, GridSquareDisplayType.Active);
            }
            else
            {
                // Create the active grid square map overlay, let it be visible
                activeGridSquareOverlay = gMapControlManager.DrawGridSquare(gridSquare, GridSquareDisplayType.Active);
            }

            SelectedAFS2GridSquare = gridSquare;
            UpdateStatusStrip();
            UpdateToolStrip();

            log.InfoFormat("Grid square {0} selected", gridSquare.Name);
        }

        private void DeselectAFSGridSquare(int x, int y)
        {
            double lat = mainMap.FromLocalToLatLng(x, y).Lat;
            double lon = mainMap.FromLocalToLatLng(x, y).Lng;

            // Get the grid square for this lat and lon
            var gridSquare = afs2Grid.GetGridSquareAtLatLon(lat, lon, afsGridSquareSelectionSize);

            if (gridSquare != null)
            {
                // If this grid square is already selected, deselect it
                if (SelectedAFS2GridSquares.ContainsKey(gridSquare.Name))
                {
                    var squareAndOverlay = SelectedAFS2GridSquares[gridSquare.Name];

                    mainMap.Overlays.Remove(squareAndOverlay.GMapOverlay);
                    SelectedAFS2GridSquares.Remove(gridSquare.Name);
                    SelectedAFS2GridSquare = null;
                }

                SelectedAFS2GridSquare = null;
                gridSquareLabel.Text = "";

                activeGridSquareOverlay.Clear();
                activeGridSquareOverlay.Dispose();
                activeGridSquareOverlay = null;

                UpdateStatusStrip();
                UpdateToolStrip();
            }

        }

        /// <summary>
        /// Clears any currently selected AFSGridSquares
        /// </summary>
        private void ClearAllSelectedAFSGridSquares()
        {
            foreach (var gridSquare in SelectedAFS2GridSquares.Values)
            {
                mainMap.Overlays.Remove(gridSquare.GMapOverlay);
            }


            if (activeGridSquareOverlay != null)
            {
                activeGridSquareOverlay.Clear();
                activeGridSquareOverlay.Dispose();
                activeGridSquareOverlay = null;
            }

            mainMap.Refresh();

            SelectedAFS2GridSquares.Clear();
            SelectedAFS2GridSquare = null;

            UpdateStatusStrip();
        }


        private void UpdateStatusStrip()
        {
            if (SelectedAFS2GridSquares.Count == 1)
            {
                statusStripLabel1.Text = String.Format("1 Grid Square Selected");
            }
            else
            {
                statusStripLabel1.Text = String.Format("{0} Grid Squares Selected", SelectedAFS2GridSquares.Count);
            }

            if (SelectedAFS2GridSquares.Count > 0)
            {
                startStopButton.Enabled = true;
            }
            else
            {
                startStopButton.Enabled = false;
            }

        }

        private void UpdateToolStrip()
        {
            if (SelectedAFS2GridSquare != null)
            {
                if (!DownloadedAFS2GridSquares.ContainsKey(SelectedAFS2GridSquare.Name))
                {
                    toolStripDownloadedLabel.Text = "Not Downloaded";
                    toolStripDownloadedLabel.Image = imageList1.Images[0];
                    resetSquareToolStripButton.Enabled = false;
                }
                else
                {
                    toolStripDownloadedLabel.Text = "Downloaded";
                    toolStripDownloadedLabel.Image = imageList1.Images[1];
                    resetSquareToolStripButton.Enabled = true;
                }
            }

            if (SelectedAFS2GridSquare != null)
            {
                openImageFolderToolstripButton.Enabled = true;
                deleteImagesToolStripButton.Enabled = true;
                openMapToolStripDropDownButton.Enabled = true;
                installSceneryToolStripButton.Enabled = true;
            }
            else
            {
                openImageFolderToolstripButton.Enabled = false;
                deleteImagesToolStripButton.Enabled = false;
                openMapToolStripDropDownButton.Enabled = false;
                installSceneryToolStripButton.Enabled = false;
            }

        }

        public void LoadDownloadedGridSquares()
        {
            var gridSquares = dataRepository.GetAllGridSquares();

            foreach (GridSquare gridSquare in gridSquares)
            {
                var afs2GridSqure = gridSquareMapper.ToAFS2GridSquare(gridSquare);
                var polygonOverlay = gMapControlManager.DrawGridSquare(afs2GridSqure, GridSquareDisplayType.Downloaded);

                var gridSquareViewModel = new GridSquareViewModel();
                gridSquareViewModel.GMapOverlay = polygonOverlay;
                gridSquareViewModel.AFS2GridSquare = afs2GridSqure;

                DownloadedAFS2GridSquares[afs2GridSqure.Name] = gridSquareViewModel;

            }
        }

        public void AddDownloadedGridSquare(AFS2GridSquare afs2GridSqure)
        {
            var polygonOverlay = gMapControlManager.DrawGridSquare(afs2GridSqure, GridSquareDisplayType.Downloaded);

            var gridSquareViewModel = new GridSquareViewModel();
            gridSquareViewModel.GMapOverlay = polygonOverlay;
            gridSquareViewModel.AFS2GridSquare = afs2GridSqure;

            DownloadedAFS2GridSquares[afs2GridSqure.Name] = gridSquareViewModel;

        }

        private void settingsButton_Click(object sender, EventArgs e)
        {
            var settingsForm = new SettingsForm();
            settingsForm.Show();
            if (settingsForm.StartPosition == FormStartPosition.CenterParent)
            {
                var x = Location.X + (Width - settingsForm.Width) / 2;
                var y = Location.Y + (Height - settingsForm.Height) / 2;
                settingsForm.Location = new System.Drawing.Point(Math.Max(x, 0), Math.Max(y, 0));
            }
        }

        private void MainMap_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                mapMouseDownLocation = new AeroScenery.Common.Point(e.X, e.Y);
            }
        }

        private void MainMap_MouseUp(object sender, MouseEventArgs e)
        {
            if (mapMouseDownLocation != null && e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                var mouseUpLocation = new System.Drawing.Point(e.X, e.Y);

                var dx = Math.Abs(mouseUpLocation.X - mapMouseDownLocation.X);
                var dy = Math.Abs(mouseUpLocation.Y - mapMouseDownLocation.Y);

                // If there was little movement it was probably meant as a click
                // rather than a drag
                if (dx < 10 && dy < 10)
                {
                    SelectAFSGridSquare(e.X, e.Y);
                }
            }

        }

        private void mainMap_DoubleClick(object sender, EventArgs e)
        {
            var evt = (MouseEventArgs)e;
            mapMouseDownLocation = null;

            double lat = mainMap.FromLocalToLatLng(evt.X, evt.Y).Lat;
            double lon = mainMap.FromLocalToLatLng(evt.X, evt.Y).Lng;

            // Get the grid square for this lat and lon
            var gridSquare = afs2Grid.GetGridSquareAtLatLon(lat, lon, afsGridSquareSelectionSize);

            if (SelectedAFS2GridSquares.ContainsKey(gridSquare.Name))
            {
                DeselectAFSGridSquare(evt.X, evt.Y);
            }


        }

        private void openInGoogleMapsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (SelectedAFS2GridSquare != null)
            {
                var selectedGridSquare = SelectedAFS2GridSquare;
                var googleMapsUrl = "https://www.google.com/maps/@{0},{1},60000m/data=!3m1!1e3";

                string latStr = selectedGridSquare.GetCenter().Lat.ToString("#.####################", CultureInfo.InvariantCulture);
                string lngStr = selectedGridSquare.GetCenter().Lng.ToString("#.####################", CultureInfo.InvariantCulture);

                System.Diagnostics.Process.Start(String.Format(googleMapsUrl, latStr, lngStr));
            }
        }

        private void openInBingMApsToolStripMenuItem_Click(object sender, EventArgs e)
        {       
            if (SelectedAFS2GridSquare != null)
            {
                var selectedGridSquare = SelectedAFS2GridSquare;
                var bingMapsUrl = "https://www.bing.com/maps/default.aspx?cp={0}~{1}&lvl=10&style=h";

                string latStr = selectedGridSquare.GetCenter().Lat.ToString("#.####################", CultureInfo.InvariantCulture);
                string lngStr = selectedGridSquare.GetCenter().Lng.ToString("#.####################", CultureInfo.InvariantCulture);

                System.Diagnostics.Process.Start(String.Format(bingMapsUrl, latStr, lngStr));
            }

        }

        private void openImageFolderToolstripButton_Click(object sender, EventArgs e)
        {
            if (SelectedAFS2GridSquare != null)
            {
                var gridSquareDirectory = AeroSceneryManager.Instance.Settings.WorkingDirectory + SelectedAFS2GridSquare.Name;

                if (Directory.Exists(gridSquareDirectory))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo()
                    {
                        FileName = gridSquareDirectory,
                        UseShellExecute = true,
                        Verb = "open"
                    });
                }
                else
                {
                    var messageBox = new CustomMessageBox(String.Format("There is no image folder yet for grid square {0}", SelectedAFS2GridSquare.Name), 
                        "AeroScenery", 
                        MessageBoxIcon.Information);

                    messageBox.ShowDialog();
                }
            }
        }

        private async void deleteImagesToolStripButton_ClickAsync(object sender, EventArgs e)
        {
            if (SelectedAFS2GridSquare != null)
            {
                var gridSquareDirectory = AeroSceneryManager.Instance.Settings.WorkingDirectory + SelectedAFS2GridSquare.Name;

                if (Directory.Exists(gridSquareDirectory))
                {
                    using (var deleteSquareOptionsForm = new DeleteSquareOptionsForm())
                    {
                        var result = deleteSquareOptionsForm.ShowDialog();
                        if (result == DialogResult.OK)
                        {
                            var deleteTask = fileManager.DeleteGridSquareFilesAsync(gridSquareDirectory, deleteSquareOptionsForm.DeleteMapImageTiles, deleteSquareOptionsForm.DeleteStitchedImages,
                                deleteSquareOptionsForm.DeleteGeoconvertRawImages, deleteSquareOptionsForm.DeleteTTCFiles);

                            var fileOperationProgressForm = new FileOperationProgressForm();
                            fileOperationProgressForm.MessageText = "Deleting Files";
                            fileOperationProgressForm.Title = "Deleting Files";

                            fileOperationProgressForm.FileOperationTask = deleteTask;
                            await fileOperationProgressForm.DoTaskAsync();
                            fileOperationProgressForm = null;
                        }
                    }

                }
                else
                {
                    var messageBox = new CustomMessageBox(String.Format("There is no image folder yet for grid square {0}", SelectedAFS2GridSquare.Name),
                        "AeroScenery",
                        MessageBoxIcon.Information);

                    messageBox.ShowDialog();
                }
            }
        }

        private void imageSourceComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            var settings = AeroSceneryManager.Instance.Settings;

            switch(imageSourceComboBox.SelectedIndex)
            {
                // Bing
                case 0:
                    settings.OrthophotoSource = OrthoPhotoSources.OrthophotoSource.Bing;
                    break;
                // Google
                case 1:
                    settings.OrthophotoSource = OrthoPhotoSources.OrthophotoSource.Google;                
                    break;
                // USGS
                case 2:
                    settings.OrthophotoSource = OrthoPhotoSources.OrthophotoSource.USGS;
                    break;
            }

            AeroSceneryManager.Instance.SaveSettings();
        }

        private void actionSetComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (uiSetFromSettings)
            {
                switch (actionSetComboBox.SelectedIndex)
                {
                    // Default
                    case 0:
                        AeroSceneryManager.Instance.Settings.ActionSet = Common.ActionSet.Default;
                        SetDefaultActions();
                        break;
                    // Custom
                    case 1:
                        AeroSceneryManager.Instance.Settings.ActionSet = Common.ActionSet.Custom;
                        SetCustomActions();
                        break;
                }

                AeroSceneryManager.Instance.SaveSettings();
            }

        }

        private void setZoomLevelLabelText()
        {
            double metersPerPixel = 0;

            switch (zoomLevelTrackBar.Value)
            {
                case 12:
                    metersPerPixel = 38.2185;
                    break;
                case 13:
                    metersPerPixel = 19.1093;
                    break;
                case 14:
                    metersPerPixel = 9.5546;
                    break;
                case 15:
                    metersPerPixel = 4.7773;
                    break;
                case 16:
                    metersPerPixel = 2.3887;
                    break;
                case 17:
                    metersPerPixel = 1.1943;
                    break;
                case 18:
                    metersPerPixel = 0.5972;
                    break;
                case 19:
                    metersPerPixel = 0.2986;
                    break;
                case 20:
                    metersPerPixel = 0.1493;
                    break;
            }

            zoomLevelLabel.Text = String.Format("{0} - {1} meters/pixel", zoomLevelTrackBar.Value, metersPerPixel.ToString("0.000"));
        }

        private void zoomLevelTrackBar_Scroll(object sender, EventArgs e)
        {
            setZoomLevelLabelText();
            AeroSceneryManager.Instance.Settings.ZoomLevel = zoomLevelTrackBar.Value;
            AeroSceneryManager.Instance.SaveSettings();
        }

        private void gridSquareLevelsCheckBoxList_ItemCheck(object sender, ItemCheckEventArgs e)
        {
            if (uiSetFromSettings && processCheckBoxListEvents)
            {
                var settings = AeroSceneryManager.Instance.Settings;

                //var checkedLevel = e.Index + 9;
                var afsLevel = (AFSLevel)afsLevelsCheckBoxList.Items[e.Index];                
                var checkedLevel = afsLevel.Level;

                if (e.NewValue == CheckState.Checked)
                {
                    afsLevel.IsChecked = true;
                }
                else
                {
                    afsLevel.IsChecked = false;
                }

                // Don't let anyone select levels that are smaller than the grid square selection size
                if (checkedLevel < afsGridSquareSelectionSize)
                {
                    e.NewValue = e.CurrentValue;

                    CustomMessageBox message = new CustomMessageBox("You cannnot selected an AFS Level bigger than the grid square selection size.", 
                        "AeroScenery", MessageBoxIcon.Information);

                    message.ShowDialog();
                }
                else
                {
                    if (settings.AFSLevelsToGenerate.Contains(checkedLevel))
                    {
                        settings.AFSLevelsToGenerate.Remove(checkedLevel);
                    }
                    else
                    {
                        settings.AFSLevelsToGenerate.Add(checkedLevel);
                    }
                }

                AeroSceneryManager.Instance.SaveSettings();
            }

        }

        private void downloadImageTileCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (downloadImageTileCheckBox.Checked)
            {
                AeroSceneryManager.Instance.Settings.DownloadImageTiles = true;
            }
            else
            {
                AeroSceneryManager.Instance.Settings.DownloadImageTiles = false;
            }

            AeroSceneryManager.Instance.SaveSettings();
        }

        private void writeTthFilesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            AeroSceneryManager.Instance.Settings.WriteTthFiles = writeTthFilesCheckBox.Checked;
            AeroSceneryManager.Instance.SaveSettings();
        }

        private void writeTtcFilesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            AeroSceneryManager.Instance.Settings.WriteTtcFiles = writeTtcFilesCheckBox.Checked;
            AeroSceneryManager.Instance.SaveSettings();
        }

        private void installSceneryIntoAFSCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            AeroSceneryManager.Instance.Settings.InstallScenery = installSceneryIntoAFSCheckBox.Checked;
            AeroSceneryManager.Instance.SaveSettings();
        }

        public void UpdateParentTaskLabel(string parentTask)
        {
            parentTaskLabel.Text = parentTask;
        }

        public void UpdateChildTaskLabel(string childTask)
        {
            childTaskLabel.Text = childTask;
        }

        public void UpdateTaskLabels(string parentTask, string childTask)
        {
            parentTaskLabel.Text = parentTask;
            childTaskLabel.Text = childTask;
        }

        public bool ActionsRunning
        {
            get
            {
                return actionsRunning;
            }
            set
            {
                actionsRunning = value;

                if (actionsRunning)
                {
                    startStopButton.Text = "Stop";
                }
                else
                {
                    startStopButton.Text = "Start";
                }
            }
        }

        private void resetSquareToolStripButton_Click(object sender, EventArgs e)
        {
            var messageBox = new CustomMessageBox("Are you sure you want to reset the downloaded status of this grid square? (No files will be deleted).",
                "AeroScenery",
                MessageBoxIcon.Question);

            messageBox.SetButtons(
                new string[] { "Yes", "No" },
                new DialogResult[] { DialogResult.Yes, DialogResult.No });

            DialogResult result = messageBox.ShowDialog();

            if (result == DialogResult.Yes)
            {
                if (SelectedAFS2GridSquare != null)
                {
                    if (DownloadedAFS2GridSquares.ContainsKey(SelectedAFS2GridSquare.Name))
                    {
                        ResetGridSquare(this, SelectedAFS2GridSquare.Name);

                        var downloadedGridSquare = DownloadedAFS2GridSquares[SelectedAFS2GridSquare.Name];
                        downloadedGridSquare.GMapOverlay.Clear();
                        downloadedGridSquare.GMapOverlay.Dispose();

                        DownloadedAFS2GridSquares.Remove(SelectedAFS2GridSquare.Name);

                        var selectedGridSquare = SelectedAFS2GridSquares[SelectedAFS2GridSquare.Name];

                        if (selectedGridSquare != null)
                        {
                            selectedGridSquare.GMapOverlay.Clear();
                            selectedGridSquare.GMapOverlay.Dispose();
                            selectedGridSquare.GMapOverlay = null;

                            SelectedAFS2GridSquares.Remove(SelectedAFS2GridSquare.Name);
                        }

                        SelectedAFS2GridSquare = null;
                        gridSquareLabel.Text = "";

                        activeGridSquareOverlay.Clear();
                        activeGridSquareOverlay.Dispose();
                        activeGridSquareOverlay = null;

                        UpdateStatusStrip();

                    }
                }
            }
        }

        public int CurrentActionProgressPercentage
        {
            get
            {
                return currentActionProgressBar.Value;
            }
            set
            {
                currentActionProgressBar.Value = value;
            }
        }

        public void ActionsComplete()
        {
            mainTabControl.SelectedIndex = 0;
            ActionsRunning = false;
            ResetProgress();
            UnlockUI();
            childTaskLabel.Text = "Finished";
        }

        private void gridSquareSelectionSizeToolstripCombo_SelectedIndexChanged(object sender, EventArgs e)
        {
            var settings = AeroSceneryManager.Instance.Settings;

            // If any grid squares are selected and the message hasn't been show before,
            // show a message to say that the selection will be lost when changing size
            if (SelectedAFS2GridSquares.Count() > 0 && shownSelectionSizeChangeInfo)
            {
                var messageBox = new CustomMessageBox("Changing the grid square selection size removes any current selections.\nAeroScenery can only process one size of grid square per run.",
                    "AeroScenery", MessageBoxIcon.Information);

                messageBox.ShowDialog();

                shownSelectionSizeChangeInfo = false;
            }

            int? minAFSLevel = null;

            switch (gridSquareSelectionSizeToolstripCombo.SelectedIndex)
            {
                // 9
                case 0:
                    afsGridSquareSelectionSize = 9;
                    ClearAllSelectedAFSGridSquares();
                    break;

                // 10
                case 1:
                    afsGridSquareSelectionSize = 10;
                    ClearAllSelectedAFSGridSquares();
                    minAFSLevel = 10;
                    break;

                // 11
                case 2:
                    afsGridSquareSelectionSize = 11;
                    ClearAllSelectedAFSGridSquares();
                    minAFSLevel = 11;
                    break;

                // 12
                case 3:
                    afsGridSquareSelectionSize = 12;
                    ClearAllSelectedAFSGridSquares();
                    minAFSLevel = 12;
                    break;

                // 13
                case 4:
                    afsGridSquareSelectionSize = 13;
                    ClearAllSelectedAFSGridSquares();
                    minAFSLevel = 13;
                    break;

                // 14
                case 5:
                    afsGridSquareSelectionSize = 14;
                    ClearAllSelectedAFSGridSquares();
                    minAFSLevel = 14;
                    break;
            }

            if (minAFSLevel.HasValue)
            {
                processCheckBoxListEvents = false;

                for (int index = 0; index < afsLevelsCheckBoxList.Items.Count; ++index)
                {
                    var afsLevel = (AFSLevel)afsLevelsCheckBoxList.Items[index];

                    if (afsLevel.Level < minAFSLevel.Value)
                    {
                        afsLevelsCheckBoxList.SetItemChecked(index, false);
                        afsLevel.IsChecked = false;
                        settings.AFSLevelsToGenerate.Remove(afsLevel.Level);
                    }
                }

                AeroSceneryManager.Instance.SaveSettings();

                processCheckBoxListEvents = true;
            }


        }

        private void AutoSelectAFSLevelsButton_Click(object sender, EventArgs e)
        {
            var zoomLevel = AeroSceneryManager.Instance.Settings.ZoomLevel;

            List<int> afsLevels = new List<int>();

            switch (afsGridSquareSelectionSize)
            {
                case 9:

                    afsLevels.Add(9);
                    afsLevels.Add(11);
                    afsLevels.Add(12);

                    if (zoomLevel > 15)
                    {
                        afsLevels.Add(13);
                    }

                    if (zoomLevel > 16)
                    {
                        afsLevels.Add(14);                    
                    }

                    if (zoomLevel > 17)
                    {
                        afsLevels.Add(15);
                    }

                    break;

                case 10:

                    afsLevels.Add(10);
                    afsLevels.Add(11);
                    afsLevels.Add(12);

                    if (zoomLevel > 15)
                    {
                        afsLevels.Add(13);
                    }

                    if (zoomLevel > 16)
                    {
                        afsLevels.Add(14);
                    }

                    if (zoomLevel > 17)
                    {
                        afsLevels.Add(15);
                    }

                    break;

                case 11:

                    afsLevels.Add(11);
                    afsLevels.Add(12);
                    afsLevels.Add(13);

                    if (zoomLevel > 16)
                    {
                        afsLevels.Add(14);
                    }

                    if (zoomLevel > 17)
                    {
                        afsLevels.Add(15);
                    }

                    break;

                case 12:

                    afsLevels.Add(12);
                    afsLevels.Add(13);

                    if (zoomLevel > 16)
                    {
                        afsLevels.Add(14);
                    }

                    if (zoomLevel > 17)
                    {
                        afsLevels.Add(15);
                    }


                    break;
                case 13:

                    afsLevels.Add(13);
                    afsLevels.Add(14);

                    if (zoomLevel > 17)
                    {
                        afsLevels.Add(15);
                    }

                    break;
                case 14:
                    afsLevels.Add(14);

                    if (zoomLevel > 17)
                    {
                        afsLevels.Add(15);
                    }
                    break;
            }

            SetAFSLevels(afsLevels);
        }

        private void SetAFSLevels(List<int> afsLevels)
        {
            // Uncheck everything first
            for (int i = 0; i < afsLevelsCheckBoxList.Items.Count; i++)
            {
                AFSLevel level = (AFSLevel)afsLevelsCheckBoxList.Items[i];
                level.IsChecked = false;
                afsLevelsCheckBoxList.SetItemChecked(i, false);
            }

            // Check what needs to be checked
            for (int i = 0; i < afsLevelsCheckBoxList.Items.Count; i++)
            {
                AFSLevel level = (AFSLevel)afsLevelsCheckBoxList.Items[i];

                if (afsLevels.Contains(level.Level))
                {
                    level.IsChecked = true;
                    afsLevelsCheckBoxList.SetItemChecked(i, level.IsChecked);
                }

            }

            AeroSceneryManager.Instance.Settings.AFSLevelsToGenerate = afsLevels;
        }


        private void MainMap_OnMapZoomChanged()
        {
            AeroSceneryManager.Instance.Settings.MapControlLastZoomLevel = Convert.ToInt32(mainMap.Zoom);
        }

        private void MainMap_OnMapDrag()
        {
            AeroSceneryManager.Instance.Settings.MapControlLastX = mainMap.Position.Lat;
            AeroSceneryManager.Instance.Settings.MapControlLastY = mainMap.Position.Lng;
        }

        private void hybridToolStripMenuItem_Click(object sender, EventArgs e)
        {

        }

        private void mapTypeToolStripDropDown_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            switch(e.ClickedItem.Tag)
            {
                case "GoogleHybrid":
                    mainMap.MapProvider = GMapProviders.GoogleHybridMap;
                    break;
                case "GoogleSatellite":
                    mainMap.MapProvider = GMapProviders.GoogleSatelliteMap;
                    break;
                case "GoogleStandard":
                    mainMap.MapProvider = GMapProviders.GoogleMap;
                    break;
                case "BingHybrid":
                    mainMap.MapProvider = GMapProviders.BingHybridMap;
                    break;
                case "BingSatellite":
                    mainMap.MapProvider = GMapProviders.BingSatelliteMap;
                    break;
                case "BingStandard":
                    mainMap.MapProvider = GMapProviders.BingMap;
                    break;
                case "OpenStreetMap":
                    mainMap.MapProvider = GMapProviders.OpenStreetMap;
                    break;
            }

            var mapProviderName = mainMap.MapProvider.GetType();
            AeroSceneryManager.Instance.Settings.MapControlLastMapType = mapProviderName.Name.Replace("Provider", "");
        }

        private void MainTabControl_Selecting(object sender, TabControlCancelEventArgs e)
        {
            // Prevent users returning to the map page if actions are running
            if (actionsRunning && e.TabPageIndex == 0)
            {
                e.Cancel = true;
            }
        }

        private void afsLevelsCheckBoxList_SelectedIndexChanged(object sender, EventArgs e)
        {

        }

        private void afsLevelsCheckBoxList_Leave(object sender, EventArgs e)
        {
            afsLevelsCheckBoxList.ClearSelected();
        }

        private void sideTabControl_Selecting(object sender, TabControlCancelEventArgs e)
        {
            // Prevent users returning to the map page if actions are running
            if (actionsRunning)
            {
                e.Cancel = true;
            }
        }

        private async void InstallSceneryToolStripButton_ClickAsync(object sender, EventArgs e)
        {
            if (SelectedAFS2GridSquare != null)
            {
                var gridSquareDirectory = AeroSceneryManager.Instance.Settings.WorkingDirectory + SelectedAFS2GridSquare.Name;

                if (Directory.Exists(gridSquareDirectory))
                {
                    var result = sceneryInstaller.ConfirmSceneryInstallation(SelectedAFS2GridSquare);

                    if (result == DialogResult.Yes)
                    {
                        var tileFiles = new List<string>();

                        var duplicateResult = sceneryInstaller.CheckForDuplicateTiles(SelectedAFS2GridSquare, out tileFiles);

                        if (tileFiles.Count == 0)
                        {
                            var noTilesMessageBox = new CustomMessageBox(String.Format("There are no TTC or TTH files for grid square {0} yet. Write them first (Write TTC Files, Write TTH Files).", SelectedAFS2GridSquare.Name),
                                "AeroScenery",
                                MessageBoxIcon.Information);

                            noTilesMessageBox.ShowDialog();
                        }
                        else if (duplicateResult == null || duplicateResult == DialogResult.OK)
                        {
                            var installTask = sceneryInstaller.InstallSceneryAsync(tileFiles);

                            var fileOperationProgressForm = new FileOperationProgressForm();
                            fileOperationProgressForm.MessageText = "Installing Scenery";
                            fileOperationProgressForm.Title = "Installing Scenery";

                            fileOperationProgressForm.FileOperationTask = installTask;
                            await fileOperationProgressForm.DoTaskAsync();
                            fileOperationProgressForm = null;

                            if (installTask.Result != null)
                            {
                                SceneryInstaller.ShowOtherCopiesMessage(new[] { installTask.Result });
                            }
                        }
                    }

                }
                else
                {
                    var messageBox = new CustomMessageBox(String.Format("There is no image folder yet for grid square {0}", SelectedAFS2GridSquare.Name),
                        "AeroScenery",
                        MessageBoxIcon.Information);

                    messageBox.ShowDialog();
                }

            }

        }
    }
}
