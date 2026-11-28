using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.Services;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class BorrowingsViewModel : ViewModelBase
{
    private readonly EquipmentBorrowingApiClient? _apiClient;

    public ObservableCollection<BorrowingItemDisplay> ActiveBorrowings { get; } = new();

    [ObservableProperty]
    private BorrowingItemDisplay? _selectedBorrowing;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackSuccess;

    [ObservableProperty]
    private bool _hasFeedback;

    public Action? OnReturnSucceeded { get; set; }

    public BorrowingsViewModel() : this(null!)
    {
    }

    public BorrowingsViewModel(EquipmentBorrowingApiClient? apiClient)
    {
        _apiClient = apiClient;
        if (_apiClient != null)
        {
            _ = RefreshAsync();
        }
    }

    public void Refresh() => _ = RefreshAsync();

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_apiClient is null) return;

        IsLoading = true;
        try
        {
            var res = await _apiClient.QueryBorrowingsAsync(status: "Active");
            if (!res.IsSuccess)
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to load active borrowings.", false);
                return;
            }

            ActiveBorrowings.Clear();
            foreach (var b in (res.Data ?? new()).OrderBy(x => x.ExpectedReturnDate))
            {
                DateTime.TryParse(b.BorrowedDate, out var borrowedDate);
                DateTime.TryParse(b.ExpectedReturnDate, out var dueDate);

                ActiveBorrowings.Add(new BorrowingItemDisplay(
                    b.Id,
                    b.FullName,
                    b.StudentId,
                    b.EquipmentName,
                    b.EquipmentId,
                    borrowedDate,
                    dueDate
                ));
            }

            if (ActiveBorrowings.Count > 0)
                SelectedBorrowing = ActiveBorrowings[0];
            else
                SelectedBorrowing = null;
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ReturnEquipmentAsync()
    {
        if (_apiClient is null) return;

        if (SelectedBorrowing is null)
        {
            ShowFeedback("Please select an active borrowing record from the list.", false);
            return;
        }

        IsLoading = true;
        try
        {
            var result = await _apiClient.ReturnBorrowingAsync(SelectedBorrowing.Id);

            if (result.IsSuccess)
            {
                ShowFeedback($"SUCCESS! Equipment '{SelectedBorrowing.EquipmentName}' returned successfully.", true);
                await RefreshAsync();
                OnReturnSucceeded?.Invoke();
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

public class BorrowingItemDisplay
{
    public int Id { get; }
    public string StudentName { get; }
    public int StudentId { get; }
    public string EquipmentName { get; }
    public int EquipmentId { get; }
    public DateTime DateBorrowed { get; }
    public DateTime DueDate { get; }
    public string Status { get; }

    public BorrowingItemDisplay(int id, string studentName, int studentId, string equipmentName, int equipmentId, DateTime dateBorrowed, DateTime dueDate)
    {
        Id = id;
        StudentName = studentName;
        StudentId = studentId;
        EquipmentName = equipmentName;
        EquipmentId = equipmentId;
        DateBorrowed = dateBorrowed;
        DueDate = dueDate;
        Status = "Active";
    }
}
