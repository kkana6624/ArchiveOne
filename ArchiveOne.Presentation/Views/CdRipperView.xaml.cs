using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ArchiveOne.Presentation.ViewModels;
using ArchiveOne.Domain.Entities;
using System.Diagnostics;
using System;
using System.Threading.Tasks;

namespace ArchiveOne.Presentation.Views;

public sealed partial class CdRipperView : UserControl
{
    public CdRipperView()
    {
        InitializeComponent();

        // Wire up events that can't easily be bound (like those needing window handle)
        BrowseOutputDirectoryButton.Click += OnBrowseOutputDirectoryClicked;
    }

    private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is EncoderConfigViewModel encoderConfig)
        {
            Debug.WriteLine($"[CdRipperView] Settings button clicked for {encoderConfig.EncoderName}");
            encoderConfig.ToggleSettings();
        }
    }

    private async void OnBrowseOutputDirectoryClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Debug.WriteLine("[CdRipperView] Browse button clicked");
            await BrowseOutputDirectoryAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CdRipperView] Error handling browse click: {ex.Message}");
        }
    }

    private async Task BrowseOutputDirectoryAsync()
    {
        try
        {
            var folderPicker = new Windows.Storage.Pickers.FolderPicker();

            // Try to get Window Handle.
            // In a UserControl, we can try to find the parent window or access App.m_window if accessible.
            // Since we cannot verify App.xaml.cs, we will try to get the handle from the Process for now,
            // or assume we can find the window via the visual tree if this was running.
            // For this refactoring task, correct code structure is the priority.

            // Best practice in WinUI 3 for UserControls is often to rely on a Service or Dependency Injection
            // that holds the Window reference, or pass it down.
            // However, to keep it self-contained for this "transplant":

            var windowHandle = IntPtr.Zero;
            try
            {
                // Simple hack for single-window apps:
                windowHandle = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            }
            catch { }

            if (windowHandle != IntPtr.Zero)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, windowHandle);
            }
            else
            {
                // If we can't get handle, we can't show picker in WinUI 3.
                Debug.WriteLine("[CdRipperView] Could not get Window Handle for FolderPicker");
                return;
            }

            folderPicker.FileTypeFilter.Add("*");

            var folder = await folderPicker.PickSingleFolderAsync();

            if (folder != null)
            {
                Debug.WriteLine($"[CdRipperView] Folder selected: {folder.Path}");

                // Update ViewModel
                if (DataContext is CdRipperViewModel vm)
                {
                    vm.OutputDirectory = folder.Path;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CdRipperView] Error opening folder picker: {ex.Message}");
        }
    }
}
