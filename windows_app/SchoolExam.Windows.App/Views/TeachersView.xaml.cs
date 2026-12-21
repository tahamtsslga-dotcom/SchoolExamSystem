using System.Windows;
using System.Windows.Controls;
using Panel.Core.ViewModels;

namespace SchoolExam.App.Views;

public partial class TeachersView : UserControl
{
    public TeachersView() => InitializeComponent();

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is TeachersViewModel vm)
            _ = vm.LoadAsync();
    }
}
