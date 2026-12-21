using System.Windows;
using System.Windows.Controls;
using Panel.Core.ViewModels;

namespace SchoolExam.App.Views;

public partial class ExamsView : UserControl
{
    private System.Windows.Threading.DispatcherTimer? _tick;

    public ExamsView()
    {
        InitializeComponent();
        Loaded += (_, _) => StartTick();
        Unloaded += (_, _) => StopTick();
    }

    // تیک ثانیه‌ای برای شمارش معکوس آزمون‌های فعال
    private void StartTick()
    {
        _tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => (DataContext as ExamsViewModel)?.TickCommand.Execute(null);
        _tick.Start();
    }

    private void StopTick() => _tick?.Stop();
}
