using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ChapterForge.Models;
using ChapterForge.ViewModels;

namespace ChapterForge;

public partial class MainWindow : Window
{
    private Point _dragStartPoint;

    public MainWindow()
    {
        InitializeComponent();
    }

    private void DataGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        var pos = e.GetPosition(ItemsGrid);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        if (ItemsGrid.SelectedItem is not ManuscriptItem dragged) return;

        var data = new DataObject(typeof(ManuscriptItem), dragged);
        DragDrop.DoDragDrop(ItemsGrid, data, DragDropEffects.Move);
    }

    private void DataGrid_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(ManuscriptItem)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void DataGrid_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(ManuscriptItem)) is not ManuscriptItem dragged) return;
        if (DataContext is not MainViewModel vm) return;

        var pos = e.GetPosition(ItemsGrid);
        var hit = ItemsGrid.InputHitTest(pos) as DependencyObject;
        while (hit != null && hit is not DataGridRow)
            hit = VisualTreeHelper.GetParent(hit);

        if (hit is DataGridRow row && row.Item is ManuscriptItem target)
        {
            var oldIndex = vm.Items.IndexOf(dragged);
            var newIndex = vm.Items.IndexOf(target);
            if (newIndex >= 0) vm.MoveItem(oldIndex, newIndex);
        }
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _dragStartPoint = e.GetPosition(ItemsGrid);
    }
}
