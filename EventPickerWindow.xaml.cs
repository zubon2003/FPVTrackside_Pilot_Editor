using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;

namespace PilotEditor
{
    public partial class EventPickerWindow : Window
    {
        public TracksideEvent SelectedEvent => listView.SelectedItem as TracksideEvent;

        public EventPickerWindow(IEnumerable<TracksideEvent> events, string title)
        {
            InitializeComponent();
            Title = title;
            listView.ItemsSource = events;
            if (listView.Items.Count > 0)
            {
                listView.SelectedIndex = 0;
            }
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedEvent == null)
            {
                MessageBox.Show("イベントを選択してください。", Title,
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            DialogResult = true;
        }

        private void ListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (SelectedEvent != null)
            {
                DialogResult = true;
            }
        }
    }
}
