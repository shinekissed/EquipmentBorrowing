using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class SelectableEquipmentItem : ObservableObject
{
    public Equipment Item { get; }

    [ObservableProperty]
    private bool _isSelected;

    public SelectableEquipmentItem(Equipment item)
    {
        Item = item;
    }
}

public partial class MultiItemBorrowViewModel : ViewModelBase
{
    private readonly EquipmentBorrowingApiClient? _apiClient;

    public ObservableCollection<Student> Students { get; } = new();
    public ObservableCollection<SelectableEquipmentItem> AvailableEquipment { get; } = new();

    [ObservableProperty]
    private Student? _selectedStudent;

    [ObservableProperty]
    private DateTime? _expectedReturnDate = DateTime.Today.AddDays(7);

    [ObservableProperty]
    private bool _simulateTransactionFailure;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackSuccess;

    [ObservableProperty]
    private bool _hasFeedback;

    public Action? OnMultiBorrowSucceeded { get; set; }

    public MultiItemBorrowViewModel() : this(null!)
    {
    }

    public MultiItemBorrowViewModel(EquipmentBorrowingApiClient? apiClient)
    {
        _apiClient = apiClient;
        if (_apiClient != null)
        {
            _ = LoadDataAsync();
        }
    }

    [RelayCommand]
    public async Task LoadDataAsync()
    {
        if (_apiClient is null) return;

        IsLoading = true;
        try
        {
            var stTask = _apiClient.GetStudentsAsync();
            var eqTask = _apiClient.GetEquipmentAsync(available: true);
            await Task.WhenAll(stTask, eqTask);

            var stRes = stTask.Result;
            var eqRes = eqTask.Result;

            if (!stRes.IsSuccess)
            {
                ShowFeedback(stRes.ErrorMessage ?? "Failed to load students.", false);
                return;
            }

            if (!eqRes.IsSuccess)
            {
                ShowFeedback(eqRes.ErrorMessage ?? "Failed to load equipment.", false);
                return;
            }

            Students.Clear();
            foreach (var student in (stRes.Data ?? new()).Where(s => s.IsEligible).OrderBy(s => s.FullName))
            {
                Students.Add(new Student(student.Id, student.StudentNumber, student.FullName, student.Contact, student.IsEligible));
            }

            if (Students.Count > 0 && (SelectedStudent is null || !Students.Any(s => s.Id == SelectedStudent.Id)))
            {
                SelectedStudent = Students[0];
            }

            AvailableEquipment.Clear();
            foreach (var eq in (eqRes.Data ?? new()).OrderBy(e => e.Name))
            {
                AvailableEquipment.Add(new SelectableEquipmentItem(new Equipment(eq.Id, eq.EquipmentCode, eq.Name, eq.Description, eq.IsAvailable)));
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task CheckoutMultiAsync()
    {
        if (_apiClient is null) return;

        if (SelectedStudent is null)
        {
            ShowFeedback("Please select a borrower student.", false);
            return;
        }

        var selectedItems = AvailableEquipment.Where(x => x.IsSelected).ToList();
        if (selectedItems.Count < 2)
        {
            ShowFeedback("Please select at least two equipment items to check out (BR-12).", false);
            return;
        }

        if (!ExpectedReturnDate.HasValue || ExpectedReturnDate.Value.Date <= DateTime.Today)
        {
            ShowFeedback("Expected return date must be strictly later than today (BR-11).", false);
            return;
        }

        var selectedIds = selectedItems.Select(x => x.Item.Id).ToList();

        IsLoading = true;
        try
        {
            var result = await _apiClient.CheckoutBatchAsync(
                SelectedStudent.Id,
                selectedIds,
                ExpectedReturnDate.Value);

            if (result.IsSuccess)
            {
                var count = result.Data?.Borrowings?.Count ?? selectedIds.Count;
                ShowFeedback($"SUCCESS! Atomically checked out {count} items for {SelectedStudent.Name}.", true);
                await LoadDataAsync();
                OnMultiBorrowSucceeded?.Invoke();
            }
            else
            {
                ShowFeedback($"FAILED: {result.ErrorMessage}", false);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ShowFeedback(string message, bool isSuccess)
    {
        FeedbackMessage = message;
        IsFeedbackSuccess = isSuccess;
        HasFeedback = true;
    }
}
