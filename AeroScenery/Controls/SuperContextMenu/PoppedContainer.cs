using System.Windows.Forms;


namespace AeroScenery.Controls
{
    public partial class PoppedContainer : UserControl
    {
        public PoppedContainer()
        {
            InitializeComponent();
        }


        protected override bool ProcessDialogKey(Keys keyData)
        {// Alt+F4 is to closing
            if ((keyData & Keys.Alt) == Keys.Alt)
                if ((keyData & Keys.F4) == Keys.F4)
                {
                    Parent.Hide();
                    return true;
                }
            
            if ((keyData & Keys.Enter) == Keys.Enter)
            {
                if (ActiveControl is Button)
                {
                    (ActiveControl as Button).PerformClick();
                    return true;
                }
            }
            
            return base.ProcessDialogKey(keyData);
        }

  

    }
}
