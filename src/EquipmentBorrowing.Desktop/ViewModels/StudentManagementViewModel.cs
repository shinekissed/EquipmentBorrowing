using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class StudentManagementViewModel : ViewModelBase
{
    private readonly EquipmentBorrowingApiClient? _apiClient;

    public ObservableCollection<Student> Students { get; } = new();

    [ObservableProperty]
    private Student? _selectedStudent;

    // Register Form Fields (UC-12)
    [ObservableProperty]
    private string _newStudentNumber = string.Empty;

    [ObservableProperty]
    private string _newName = string.Empty;

    [ObservableProperty]
    private string _newContactInfo = string.Empty;

    // Edit Form Fields (UC-13)
    [ObservableProperty]
    private string _editStudentNumber = string.Empty;

    [ObservableProperty]
    private string _editName = string.Empty;

    [ObservableProperty]
    private string _editContactInfo = string.Empty;

    // Loading & Feedback
    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _feedbackMessage;

    [ObservableProperty]
    private bool _isFeedbackSuccess;

    [ObservableProperty]
    private bool _hasFeedback;

    public StudentManagementViewModel() : this(null!)
    {
    }

    public StudentManagementViewModel(EquipmentBorrowingApiClient? apiClient)
    {
        _apiClient = apiClient;
        if (_apiClient != null)
        {
            _ = LoadStudentsAsync();
        }
    }

    partial void OnSelectedStudentChanged(Student? value)
    {
        if (value is not null)
        {
            EditStudentNumber = value.StudentNumber;
            EditName = value.Name;
            EditContactInfo = value.ContactInfo ?? string.Empty;
        }
        else
        {
            EditStudentNumber = string.Empty;
            EditName = string.Empty;
            EditContactInfo = string.Empty;
        }
    }

    [RelayCommand]
    public async Task LoadStudentsAsync()
    {
        if (_apiClient is null) return;

        IsLoading = true;
        try
        {
            var res = await _apiClient.GetStudentsAsync();
            if (!res.IsSuccess)
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to load students.", false);
                return;
            }

            Students.Clear();
            foreach (var student in (res.Data ?? new()).OrderBy(s => s.FullName))
            {
                Students.Add(new Student(student.Id, student.StudentNumber, student.FullName, student.Contact, student.IsEligible));
            }

            if (SelectedStudent is not null)
            {
                SelectedStudent = Students.FirstOrDefault(s => s.Id == SelectedStudent.Id);
            }
            else if (Students.Count > 0)
            {
                SelectedStudent = Students[0];
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task RegisterStudentAsync()
    {
        if (_apiClient is null) return;

        IsLoading = true;
        try
        {
            var res = await _apiClient.CreateStudentAsync(
                NewStudentNumber,
                NewName,
                string.IsNullOrWhiteSpace(NewContactInfo) ? null : NewContactInfo);

            if (res.IsSuccess)
            {
                ShowFeedback($"Student '{NewName}' registered successfully.", true);
                NewStudentNumber = string.Empty;
                NewName = string.Empty;
                NewContactInfo = string.Empty;
                await LoadStudentsAsync();
            }
            else
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to register student.", false);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task UpdateStudentAsync()
    {
        if (_apiClient is null) return;

        if (SelectedStudent is null)
        {
            ShowFeedback("Please select a student from the list first.", false);
            return;
        }

        IsLoading = true;
        try
        {
            var res = await _apiClient.UpdateStudentAsync(
                SelectedStudent.Id,
                EditStudentNumber,
                EditName,
                string.IsNullOrWhiteSpace(EditContactInfo) ? null : EditContactInfo);

            if (res.IsSuccess)
            {
                ShowFeedback("Student details updated successfully.", true);
                var currentId = SelectedStudent.Id;
                await LoadStudentsAsync();
                SelectedStudent = Students.FirstOrDefault(s => s.Id == currentId);
            }
            else
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to update student.", false);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ToggleEligibilityAsync()
    {
        if (SelectedStudent is null)
        {
            ShowFeedback("Please select a student to change eligibility.", false);
            return;
        }

        await SetEligibilityAsync(!SelectedStudent.IsEligible);
    }

    [RelayCommand]
    public async Task PermitStudentAsync()
    {
        if (SelectedStudent is null)
        {
            ShowFeedback("Please select a student first.", false);
            return;
        }

        await SetEligibilityAsync(true);
    }

    [RelayCommand]
    public async Task RestrictStudentAsync()
    {
        if (SelectedStudent is null)
        {
            ShowFeedback("Please select a student first.", false);
            return;
        }

        await SetEligibilityAsync(false);
    }

    private async Task SetEligibilityAsync(bool isEligible)
    {
        if (_apiClient is null || SelectedStudent is null) return;

        IsLoading = true;
        try
        {
            var res = await _apiClient.UpdateEligibilityAsync(SelectedStudent.Id, isEligible);
            if (res.IsSuccess)
            {
                var actionText = isEligible ? "allowed to borrow" : "restricted from borrowing";
                ShowFeedback($"{SelectedStudent.Name} is now {actionText}.", true);
                var currentId = SelectedStudent.Id;
                await LoadStudentsAsync();
                SelectedStudent = Students.FirstOrDefault(s => s.Id == currentId);
            }
            else
            {
                ShowFeedback(res.ErrorMessage ?? "Failed to update eligibility.", false);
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
