using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Application.DTOs;
using EquipmentBorrowing.Desktop.Services;
using EquipmentBorrowing.Domain;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class BorrowingsSearchSortViewModel : ViewModelBase
{
    private readonly EquipmentBorrowingApiClient? _apiClient;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private BorrowingStatusFilter _selectedStatusFilter = BorrowingStatusFilter.All;

    [ObservableProperty]
    private BorrowingSortField _selectedSortField = BorrowingSortField.CheckoutDate;

    [ObservableProperty]
    private bool _sortAscending;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasNoResults;

    [ObservableProperty]
    private string _resultsCountMessage = string.Empty;

    public ObservableCollection<BorrowingRecordDto> Results { get; } = new();

    public BorrowingStatusFilter[] StatusFilters { get; } = Enum.GetValues<BorrowingStatusFilter>();
    public BorrowingSortField[] SortFields { get; } = Enum.GetValues<BorrowingSortField>();

    public BorrowingsSearchSortViewModel() : this(null!)
    {
    }

    public BorrowingsSearchSortViewModel(EquipmentBorrowingApiClient? apiClient)
    {
        _apiClient = apiClient;
        if (_apiClient != null)
        {
            _ = SearchAsync();
        }
    }

    [RelayCommand]
    public async Task SearchAsync()
    {
        if (_apiClient is null) return;

        IsLoading = true;
        try
        {
            var statusStr = SelectedStatusFilter.ToString();
            var sortStr = SelectedSortField == BorrowingSortField.CheckoutDate ? "borrowedDate" : "expectedReturnDate";
            var dirStr = SortAscending ? "asc" : "desc";

            var res = await _apiClient.QueryBorrowingsAsync(
                search: SearchText,
                status: statusStr,
                sort: sortStr,
                direction: dirStr);

            Results.Clear();
            if (res.IsSuccess && res.Data != null)
            {
                foreach (var item in res.Data)
                {
                    DateTime.TryParse(item.BorrowedDate, out var dateBorrowed);
                    DateTime.TryParse(item.ExpectedReturnDate, out var expectedDate);
                    DateTime? actualDate = null;
                    if (!string.IsNullOrEmpty(item.ReturnedDate) && DateTime.TryParse(item.ReturnedDate, out var ad))
                        actualDate = ad;

                    Enum.TryParse<BorrowingStatus>(item.Status, out var status);

                    Results.Add(new BorrowingRecordDto(
                        item.Id,
                        item.StudentId,
                        item.StudentNumber,
                        item.FullName,
                        item.EquipmentId,
                        item.EquipmentCode,
                        item.EquipmentName,
                        dateBorrowed,
                        expectedDate,
                        actualDate,
                        status
                    ));
                }

                HasNoResults = Results.Count == 0;
                ResultsCountMessage = $"{Results.Count} record(s) found";
            }
            else
            {
                HasNoResults = true;
                ResultsCountMessage = res.ErrorMessage ?? "Search failed.";
            }
        }
        catch (Exception ex)
        {
            Results.Clear();
            HasNoResults = true;
            ResultsCountMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ClearCriteriaAsync()
    {
        SearchText = string.Empty;
        SelectedStatusFilter = BorrowingStatusFilter.All;
        SelectedSortField = BorrowingSortField.CheckoutDate;
        SortAscending = false;
        await SearchAsync();
    }

    partial void OnSelectedStatusFilterChanged(BorrowingStatusFilter value) => _ = SearchAsync();
    partial void OnSelectedSortFieldChanged(BorrowingSortField value) => _ = SearchAsync();
    partial void OnSortAscendingChanged(bool value) => _ = SearchAsync();
}
