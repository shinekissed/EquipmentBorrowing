using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Application.DTOs;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class BorrowingHistoryViewModel : ViewModelBase
{
    private readonly EquipmentBorrowingApiClient? _apiClient;

    // UC-07: Student History
    public ObservableCollection<Student> Students { get; } = new();
    public ObservableCollection<BorrowingRecordDto> StudentHistory { get; } = new();

    [ObservableProperty]
    private Student? _selectedStudent;

    [ObservableProperty]
    private bool _isStudentHistoryLoading;

    [ObservableProperty]
    private bool _hasNoStudentHistory;

    // UC-08: Equipment History
    public ObservableCollection<Equipment> EquipmentList { get; } = new();
    public ObservableCollection<BorrowingRecordDto> EquipmentHistory { get; } = new();

    [ObservableProperty]
    private Equipment? _selectedEquipment;

    [ObservableProperty]
    private bool _isEquipmentHistoryLoading;

    [ObservableProperty]
    private bool _hasNoEquipmentHistory;

    // Feedback
    [ObservableProperty]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackSuccess;

    [ObservableProperty]
    private bool _hasFeedback;

    public BorrowingHistoryViewModel() : this(null!)
    {
    }

    public BorrowingHistoryViewModel(EquipmentBorrowingApiClient? apiClient)
    {
        _apiClient = apiClient;
        if (_apiClient != null)
        {
            _ = RefreshAsync();
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (_apiClient is null) return;

        try
        {
            var stTask = _apiClient.GetStudentsAsync();
            var eqTask = _apiClient.GetEquipmentAsync();
            await Task.WhenAll(stTask, eqTask);

            var stRes = stTask.Result;
            var eqRes = eqTask.Result;

            Students.Clear();
            if (stRes.IsSuccess)
            {
                foreach (var s in (stRes.Data ?? new()).OrderBy(x => x.FullName))
                {
                    Students.Add(new Student(s.Id, s.StudentNumber, s.FullName, s.Contact, s.IsEligible));
                }
            }

            EquipmentList.Clear();
            if (eqRes.IsSuccess)
            {
                foreach (var e in (eqRes.Data ?? new()).OrderBy(x => x.Name))
                {
                    EquipmentList.Add(new Equipment(e.Id, e.EquipmentCode, e.Name, e.Description, e.IsAvailable));
                }
            }

            if (Students.Count > 0 && SelectedStudent is null)
                SelectedStudent = Students[0];

            if (EquipmentList.Count > 0 && SelectedEquipment is null)
                SelectedEquipment = EquipmentList[0];
        }
        catch (Exception ex)
        {
            ShowFeedback($"Failed to load master records: {ex.Message}", false);
        }
    }

    partial void OnSelectedStudentChanged(Student? value)
    {
        if (value is not null)
        {
            _ = LoadStudentHistoryAsync(value.Id);
        }
        else
        {
            StudentHistory.Clear();
            HasNoStudentHistory = true;
        }
    }

    private async Task LoadStudentHistoryAsync(int studentId)
    {
        if (_apiClient is null) return;

        IsStudentHistoryLoading = true;
        try
        {
            var res = await _apiClient.GetStudentHistoryAsync(studentId);
            StudentHistory.Clear();

            if (res.IsSuccess && res.Data != null)
            {
                foreach (var r in res.Data)
                {
                    DateTime.TryParse(r.BorrowedDate, out var dateBorrowed);
                    DateTime.TryParse(r.ExpectedReturnDate, out var expectedDate);
                    DateTime? actualDate = null;
                    if (!string.IsNullOrEmpty(r.ReturnedDate) && DateTime.TryParse(r.ReturnedDate, out var ad))
                        actualDate = ad;

                    Enum.TryParse<BorrowingStatus>(r.Status, out var status);

                    StudentHistory.Add(new BorrowingRecordDto(
                        r.Id,
                        r.StudentId,
                        r.StudentNumber,
                        r.FullName,
                        r.EquipmentId,
                        r.EquipmentCode,
                        r.EquipmentName,
                        dateBorrowed,
                        expectedDate,
                        actualDate,
                        status
                    ));
                }
            }
            else
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to load student history.", false);
            }

            HasNoStudentHistory = StudentHistory.Count == 0;
        }
        finally
        {
            IsStudentHistoryLoading = false;
        }
    }

    partial void OnSelectedEquipmentChanged(Equipment? value)
    {
        if (value is not null)
        {
            _ = LoadEquipmentHistoryAsync(value.Id);
        }
        else
        {
            EquipmentHistory.Clear();
            HasNoEquipmentHistory = true;
        }
    }

    private async Task LoadEquipmentHistoryAsync(int equipmentId)
    {
        if (_apiClient is null) return;

        IsEquipmentHistoryLoading = true;
        try
        {
            var res = await _apiClient.GetEquipmentHistoryAsync(equipmentId);
            EquipmentHistory.Clear();

            if (res.IsSuccess && res.Data != null)
            {
                foreach (var r in res.Data)
                {
                    DateTime.TryParse(r.BorrowedDate, out var dateBorrowed);
                    DateTime.TryParse(r.ExpectedReturnDate, out var expectedDate);
                    DateTime? actualDate = null;
                    if (!string.IsNullOrEmpty(r.ReturnedDate) && DateTime.TryParse(r.ReturnedDate, out var ad))
                        actualDate = ad;

                    Enum.TryParse<BorrowingStatus>(r.Status, out var status);

                    EquipmentHistory.Add(new BorrowingRecordDto(
                        r.Id,
                        r.StudentId,
                        r.StudentNumber,
                        r.FullName,
                        r.EquipmentId,
                        r.EquipmentCode,
                        r.EquipmentName,
                        dateBorrowed,
                        expectedDate,
                        actualDate,
                        status
                    ));
                }
            }
            else
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to load equipment history.", false);
            }

            HasNoEquipmentHistory = EquipmentHistory.Count == 0;
        }
        finally
        {
            IsEquipmentHistoryLoading = false;
        }
    }

    private void ShowFeedback(string message, bool isSuccess)
    {
        FeedbackMessage = message;
        IsFeedbackSuccess = isSuccess;
        HasFeedback = true;
    }
}
