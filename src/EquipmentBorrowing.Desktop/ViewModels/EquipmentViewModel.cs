using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class EquipmentViewModel : ViewModelBase
{
    private readonly EquipmentBorrowingApiClient? _apiClient;

    public ObservableCollection<Equipment> EquipmentList { get; } = new();
    public ObservableCollection<Student> Students { get; } = new();

    [ObservableProperty]
    private Equipment? _selectedEquipment;

    [ObservableProperty]
    private Student? _selectedStudent;

    [ObservableProperty]
    private DateTime? _expectedReturnDate = DateTime.Today.AddDays(7);

    // Register Form Fields (UC-15)
    [ObservableProperty]
    private string _newIdentifier = string.Empty;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string _newDescription = string.Empty;

    // Edit Form Fields (UC-16)
    [ObservableProperty]
    private string _editIdentifier = string.Empty;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string _editDescription = string.Empty;

    // Loading & Feedback Banner
    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackSuccess;

    [ObservableProperty]
    private bool _hasFeedback;

    private bool _hasRefreshError;

    public Action? OnBorrowSucceeded { get; set; }

    public EquipmentViewModel() : this(null!)
    {
    }

    public EquipmentViewModel(EquipmentBorrowingApiClient? apiClient)
    {
        _apiClient = apiClient;
        if (_apiClient != null)
        {
            _ = RefreshAsync();
        }
    }

    partial void OnSelectedEquipmentChanged(Equipment? value)
    {
        if (value is not null)
        {
            EditIdentifier = value.Identifier;
            EditName = value.Name;
            EditDescription = value.Description ?? string.Empty;
        }
        else
        {
            EditIdentifier = string.Empty;
            EditName = string.Empty;
            EditDescription = string.Empty;
        }
    }

    public void Refresh() => _ = RefreshAsync();

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_apiClient == null) return;

        IsLoading = true;
        try
        {
            var eqTask = _apiClient.GetEquipmentAsync();
            var stTask = _apiClient.GetStudentsAsync();
            await Task.WhenAll(eqTask, stTask);

            var eqRes = eqTask.Result;
            var stRes = stTask.Result;

            if (!eqRes.IsSuccess)
            {
                ShowFeedback(eqRes.ErrorMessage ?? "Failed to load equipment from API.", false, isRefreshError: true);
                return;
            }

            if (!stRes.IsSuccess)
            {
                ShowFeedback(stRes.ErrorMessage ?? "Failed to load students from API.", false, isRefreshError: true);
                return;
            }

            if (_hasRefreshError)
            {
                _hasRefreshError = false;
                HasFeedback = false;
                FeedbackMessage = null;
            }

            EquipmentList.Clear();
            foreach (var item in (eqRes.Data ?? new()).OrderBy(e => e.Name))
            {
                EquipmentList.Add(new Equipment(item.Id, item.EquipmentCode, item.Name, item.Description, item.IsAvailable));
            }

            Students.Clear();
            foreach (var s in (stRes.Data ?? new()).OrderBy(s => s.FullName))
            {
                Students.Add(new Student(s.Id, s.StudentNumber, s.FullName, s.Contact, s.IsEligible));
            }

            if (EquipmentList.Count > 0 && (SelectedEquipment is null || !EquipmentList.Any(e => e.Id == SelectedEquipment.Id)))
                SelectedEquipment = EquipmentList[0];

            if (Students.Count > 0 && (SelectedStudent is null || !Students.Any(s => s.Id == SelectedStudent.Id)))
                SelectedStudent = Students[0];
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task BorrowEquipmentAsync()
    {
        if (_apiClient is null) return;

        if (SelectedEquipment is null)
        {
            ShowFeedback("Please select an equipment item from the list.", false);
            return;
        }

        if (SelectedStudent is null)
        {
            ShowFeedback("Please select a borrower student.", false);
            return;
        }

        if (!ExpectedReturnDate.HasValue || ExpectedReturnDate.Value.Date <= DateTime.Today)
        {
            ShowFeedback("Expected return date must be later than today.", false);
            return;
        }

        IsLoading = true;
        try
        {
            var result = await _apiClient.BorrowSingleAsync(
                studentId: SelectedStudent.Id,
                equipmentId: SelectedEquipment.Id,
                expectedReturnDate: ExpectedReturnDate.Value);

            if (result.IsSuccess)
            {
                ShowFeedback($"SUCCESS! Borrowing #{result.Data?.Id} recorded for {SelectedStudent.Name}.", true);
                await RefreshAsync();
                OnBorrowSucceeded?.Invoke();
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

    [RelayCommand]
    public async Task RegisterEquipmentAsync()
    {
        if (_apiClient is null) return;

        IsLoading = true;
        try
        {
            var result = await _apiClient.CreateEquipmentAsync(
                NewIdentifier,
                NewName,
                string.IsNullOrWhiteSpace(NewDescription) ? null : NewDescription);

            if (result.IsSuccess)
            {
                ShowFeedback($"Equipment '{NewName}' registered successfully.", true);
                NewIdentifier = string.Empty;
                NewName = string.Empty;
                NewDescription = string.Empty;
                await RefreshAsync();
            }
            else
            {
                ShowFeedback(result.ErrorMessage ?? "Failed to register equipment.", false);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task UpdateEquipmentAsync()
    {
        if (_apiClient is null) return;

        if (SelectedEquipment is null)
        {
            ShowFeedback("Please select an equipment item from the list first.", false);
            return;
        }

        IsLoading = true;
        try
        {
            var result = await _apiClient.UpdateEquipmentAsync(
                SelectedEquipment.Id,
                EditIdentifier,
                EditName,
                string.IsNullOrWhiteSpace(EditDescription) ? null : EditDescription);

            if (result.IsSuccess)
            {
                ShowFeedback("Equipment details updated successfully.", true);
                var currentId = SelectedEquipment.Id;
                await RefreshAsync();
                SelectedEquipment = EquipmentList.FirstOrDefault(e => e.Id == currentId);
            }
            else
            {
                ShowFeedback(result.ErrorMessage ?? "Failed to update equipment.", false);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ShowFeedback(string message, bool isSuccess, bool isRefreshError = false)
    {
        _hasRefreshError = isRefreshError;
        FeedbackMessage = message;
        IsFeedbackSuccess = isSuccess;
        HasFeedback = true;
    }
}
