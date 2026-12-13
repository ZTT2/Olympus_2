using Avalonia.Controls;

namespace Olympus_2.Views;

/// <summary>The Columns step of a CSV import (shared block #17): one row per column with its field (<see cref="ViewModels.CsvColumnRow"/>).</summary>
public partial class CsvColumnsStep : UserControl
{
    public CsvColumnsStep()
    {
        InitializeComponent();
    }
}
