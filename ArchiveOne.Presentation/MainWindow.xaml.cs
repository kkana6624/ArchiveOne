using Microsoft.UI.Xaml;
using ArchiveOne.Presentation.ViewModels;

namespace ArchiveOne.Presentation;

/// <summary>
/// The main window of the application.
/// </summary>
public sealed partial class MainWindow : Window
{
    /// <summary>
    /// Gets the view model for this window.
    /// </summary>
    public MainViewModel ViewModel { get; }

    /// <summary>
    /// Initializes a new instance of the MainWindow class.
    /// </summary>
    public MainWindow(MainViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }
}
