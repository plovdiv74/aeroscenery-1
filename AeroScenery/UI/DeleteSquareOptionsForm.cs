using System;
using System.Windows.Forms;

namespace AeroScenery.UI
{
    public partial class DeleteSquareOptionsForm : Form
    {
        public bool DeleteMapImageTiles { get; set; }
        public bool DeleteStitchedImages { get; set; }
        public bool DeleteGeoconvertRawImages { get; set; }
        public bool DeleteTTCFiles { get; set; }

        public DeleteSquareOptionsForm()
        {
            InitializeComponent();
        }

        private void mapImageTilesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            DeleteMapImageTiles = mapImageTilesCheckBox.Checked;

            if (!mapImageTilesCheckBox.Checked)
            {
                allFilesCheckBox.Checked = false;
            }
        }

        private void stitchedImagesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            DeleteStitchedImages = stitchedImagesCheckBox.Checked;

            if (!stitchedImagesCheckBox.Checked)
            {
                allFilesCheckBox.Checked = false;
            }
        }

        private void rawImagesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            DeleteGeoconvertRawImages = rawImagesCheckBox.Checked;

            if (!rawImagesCheckBox.Checked)
            {
                allFilesCheckBox.Checked = false;
            }
        }

        private void ttcFilesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            DeleteTTCFiles = ttcFilesCheckBox.Checked;

            if (!ttcFilesCheckBox.Checked)
            {
                allFilesCheckBox.Checked = false;
            }
        }

        private void allFilesCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (allFilesCheckBox.Checked)
            {
                mapImageTilesCheckBox.Checked = true;
                stitchedImagesCheckBox.Checked = true;
                rawImagesCheckBox.Checked = true;
                ttcFilesCheckBox.Checked = true;
            }
        }

        private void okButton_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
