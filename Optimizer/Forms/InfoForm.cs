using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class InfoForm : Form {
        public InfoForm(string info) : this(null, info, false)
        {
        }

        public InfoForm(string title, string info) : this(title, info, true)
        {
        }

        InfoForm(string title, string info, bool focusDescription)
        {
            InitializeComponent();
            CheckForIllegalCrossThreadCalls = false;

            OptionsHelper.ApplyTheme(this);

            string heading = string.IsNullOrWhiteSpace(title) ? "Information" : title.Trim();
            Text = string.IsNullOrWhiteSpace(title) ? string.Empty : heading;
            AccessibleName = heading;
            AccessibleRole = AccessibleRole.Dialog;

            txtInfo.Text = info ?? string.Empty;
            txtInfo.AccessibleName = heading;
            txtInfo.AccessibleRole = AccessibleRole.Text;
            txtInfo.TabStop = true;

            if (focusDescription)
            {
                Shown += (sender, args) =>
                {
                    txtInfo.Focus();
                    txtInfo.SelectionStart = 0;
                    txtInfo.SelectionLength = 0;
                };
            }

            // translate UI elements
            if (OptionsHelper.CurrentOptions.LanguageCode != LanguageCode.EN) Translate();
        }

        private void Translate()
        {
            Dictionary<string, string> translationList = OptionsHelper.TranslationList.ToObject<Dictionary<string, string>>();

            Control element;

            foreach (var x in translationList)
            {
                if (x.Key == null || x.Key == string.Empty) continue;
                element = this.Controls.Find(x.Key, true).FirstOrDefault();

                if (element == null) continue;

                element.Text = x.Value;
            }
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void Info_Load(object sender, EventArgs e)
        {

        }

        private void copyIPB_Click(object sender, EventArgs e)
        {
            try
            {
                Clipboard.SetText(txtInfo.Text);
            }
            catch { }
        }
    }
}
