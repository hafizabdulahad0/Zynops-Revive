using System.Windows;
using ZynOps.Revive.App.ViewModels;

namespace ZynOps.Revive.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
