using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels.Scanner;

namespace Olympus_2.Views.Scanner;

/// <summary>The Scanner tab's view: opens and closes the console windows the page asks for (D37).</summary>
public partial class ScannerTabView : UserControl
{
    private readonly List<ScannerConsoleWindow> _windows = new();
    private ScannerTabViewModel? _vm;

    public ScannerTabView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        DetachedFromVisualTree += (_, _) => CloseAll();
        AttachedToVisualTree += (_, _) => _vm?.LoadProtocols();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null)
        {
            _vm.ConsoleRequested -= OnConsoleRequested;
            _vm.ConsolesCloseRequested -= OnCloseRequested;
        }
        _vm = DataContext as ScannerTabViewModel;
        if (_vm is not null)
        {
            _vm.ConsoleRequested += OnConsoleRequested;
            _vm.ConsolesCloseRequested += OnCloseRequested;
        }
    }

    private void OnConsoleRequested(object? sender, ScannerConsoleViewModel console)
    {
        var window = new ScannerConsoleWindow { DataContext = console };
        console.OpenImages ??= paths => Olympus_2.Views.DicomViewerWindow.OpenSimulatedAsync(paths);
        window.Closed += (_, _) =>
        {
            console.Close();   // a scan still running stops with its window
            _windows.Remove(window);
        };
        _windows.Add(window);
        if (TopLevel.GetTopLevel(this) is Window owner) window.Show(owner);
        else window.Show();
    }

    private void OnCloseRequested(object? sender, EventArgs e) => CloseAll();

    private void CloseAll()
    {
        foreach (var w in _windows.ToArray()) w.Close();
        _windows.Clear();
    }

    private void OnWorklistDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm?.StartExamCommand.CanExecute(null) == true) _vm.StartExamCommand.Execute(null);
    }
}
