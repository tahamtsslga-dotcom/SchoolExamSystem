using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;
using Panel.Core.Models;
using Panel.Core.ViewModels;

namespace SchoolExam.App.Views;

public partial class MonitorView : UserControl
{
    public MonitorView() => InitializeComponent();

    // کلیک روی کاشی → بزرگ‌نمایی تصویر
    private void OnTileClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: StudentTile tile } &&
            DataContext is MonitorViewModel vm && tile.FrameBytes != null)
        {
            vm.ZoomCommand.Execute(tile);
        }
    }

    private void OnCloseZoom(object sender, MouseButtonEventArgs e)
    {
        (DataContext as MonitorViewModel)?.CloseZoomCommand.Execute(null);
    }

    // جلوگیری از بستن پنل با کلیک روی خود کارت
    private void OnNoClose(object sender, MouseButtonEventArgs e) { }
}

// null بایت‌ها → نمایش «بدون تصویر»
public class NullToVisConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        value == null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}

// رویداد هشدار → قرمز
public class AlertToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        value is true
            ? Application.Current.Resources["DangerBrush"]
            : Application.Current.Resources["TextBrush"];

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
