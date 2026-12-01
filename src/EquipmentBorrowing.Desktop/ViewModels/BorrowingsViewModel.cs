using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.Services;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class BorrowingsViewModel : ViewModelBase
{
    private readonly IApiClient _api;

    public ObservableCollection<ApiBorrowingDto> ActiveBorrowings { get; } = [];

    [ObservableProperty]
    private ApiBorrowingDto? selectedBorrowing;

    [ObservableProperty]
    private DateTimeOffset? returnDate = DateTimeOffset.Now;

    [ObservableProperty]
    private string? statusMessage;

    [ObservableProperty]
    private bool isSuccess;

    [ObservableProperty]
    private bool hasMessage;

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool hasUnknownOutcome;

    public BorrowingsViewModel(IApiClient api)
    {
        _api = api;
    }

    [RelayCommand]
    public async Task LoadBorrowingsAsync()
    {
        IsLoading = true;
        try
        {
            var items = await _api.GetActiveBorrowingsAsync();
            ActiveBorrowings.Clear();
            foreach (var item in items)
            {
                ActiveBorrowings.Add(item);
            }
        }
        catch (ApiClientException ex)
        {
            HasMessage = true;
            IsSuccess = false;
            StatusMessage = ex.Message;
        }
        catch (Exception ex)
        {
            HasMessage = true;
            IsSuccess = false;
            StatusMessage = $"Unable to load borrowings: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task ReturnAsync()
    {
        HasMessage = false;
        HasUnknownOutcome = false;

        if (SelectedBorrowing is null)
        {
            StatusMessage = "Please select an active borrowing to return.";
            IsSuccess = false;
            HasMessage = true;
            return;
        }

        IsLoading = true;
        try
        {
            ApiOperationResult result = await _api.ReturnEquipmentAsync(SelectedBorrowing.Id);
            StatusMessage = result.Message;
            IsSuccess = result.Success;
            HasMessage = true;
            HasUnknownOutcome = result.Outcome == ApiOutcomeKind.UnknownOutcome;

            if (result.Success)
            {
                var items = await _api.GetActiveBorrowingsAsync();
                ActiveBorrowings.Clear();
                foreach (var item in items)
                {
                    ActiveBorrowings.Add(item);
                }
            }
            else if (result.Outcome == ApiOutcomeKind.UnknownOutcome)
            {
                // Do not retry mutation; attempt read-only refresh to verify current state
                try
                {
                    var items = await _api.GetActiveBorrowingsAsync();
                    ActiveBorrowings.Clear();
                    foreach (var item in items)
                    {
                        ActiveBorrowings.Add(item);
                    }
                }
                catch
                {
                    // Preserve unknown-outcome warning if API remains unreachable
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }
}
