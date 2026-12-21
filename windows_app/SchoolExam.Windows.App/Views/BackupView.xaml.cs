using System.Windows;
using System.Windows.Controls;
using Panel.Core.ViewModels;

namespace SchoolExam.App.Views;

public partial class BackupView : UserControl
{
    public BackupView() => InitializeComponent();

    private void OnLoadClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is BackupViewModel vm)
            _ = vm.LoadAsync();
    }
}
