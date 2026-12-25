using Avalonia.Controls;

namespace CCSaver.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var vm = new MainViewModel
        {
            StorageProvider = () => StorageProvider,
            QuitApp = Close,
        };
        DataContext = vm;
        Opened += async (_, _) => await vm.StartAsync();
    }
}
