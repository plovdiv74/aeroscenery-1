using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AeroScenery.UI
{
    public partial class FileOperationProgressForm : Form
    {
        public string MessageText
        {
            get
            {
                return messageLabel.Text;
            }
            set
            {
                messageLabel.Text = value;
            }
        }

        public string Title
        {
            get
            {
                return Text;
            }
            set
            {
                Text = value;
            }
        }

        public Task FileOperationTask { get; set; }

        private bool processing { get; set; }

        public FileOperationProgressForm()
        {
            InitializeComponent();
        }

        public async Task DoTaskAsync()
        {
            processing = true;
            Show();

            await FileOperationTask;

            processing = false;
            Close();
        }

        private void FileOperationProgressForm_Load(object sender, EventArgs e)
        {

        }

        private void FileOperationProgressForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            // If the file operation is processing, prevent close
            if (processing)
            {
                e.Cancel = true;
            }
        }
    }
}
