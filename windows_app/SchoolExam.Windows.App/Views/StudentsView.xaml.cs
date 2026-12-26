using System.Windows;
using System.Windows.Controls;
using Panel.Core.ViewModels;

namespace SchoolExam.App.Views;

public partial class StudentsView : UserControl
{
    public StudentsView() => InitializeComponent();

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is StudentsViewModel vm)
            _ = vm.LoadAsync();
    }
}
