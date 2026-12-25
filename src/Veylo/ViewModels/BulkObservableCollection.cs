using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace Veylo.ViewModels;

/// <summary>
/// Replaces the whole list with one Reset notification. Adding rows one by one would make the
/// view and the grid re-read the source once per row.
/// </summary>
sealed class BulkObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var item in items) Items.Add(item);
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
