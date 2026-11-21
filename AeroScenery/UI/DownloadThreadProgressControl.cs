using System;
using System.Windows.Forms;

namespace AeroScenery.UI
{
    public partial class DownloadThreadProgressControl : UserControl
    {
        public DownloadThreadProgressControl()
        {
            InitializeComponent();
        }

        private void label3_Click(object sender, EventArgs e)
        {

        }

        private void label4_Click(object sender, EventArgs e)
        {

        }

        public void SetProgressPercentage(int percentage)
        {
            progressBar.Value = percentage;
            percentageLabel.Text = percentage.ToString() + "%";
        }

        public void SetDownloadThreadNumber(int number)
        {
            downloadThreadNumberLabel.Text = number.ToString();
        }

        public void SetImageTileCount(int imageTilesDone, int totalImageTiles)
        {
            imageTileCountLabel.Text = String.Format("{0} of {1} Image Tiles Downloaded", imageTilesDone, totalImageTiles);
        }

        public void Reset()
        {
            SetProgressPercentage(0);
            imageTileCountLabel.Text = "- of - Image Tiles Downloaded";
        }
    }
}
