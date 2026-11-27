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

    public BorrowingsViewModel(IApiClient api)
    {
        _api = api;
    }

    [RelayCommand]
    public async Task LoadBorrowingsAsync()
    {
        try
        {
            ActiveBorrowings.Clear();
            var items = await _api.GetActiveBorrowingsAsync();
            foreach (var item in items)
            {
                ActiveBorrowings.Add(item);
            }
        }
        catch (Exception ex)
        {
            HasMessage = true;
            IsSuccess = false;
            StatusMessage = $"Unable to load borrowings: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ReturnAsync()
    {
        HasMessage = false;

        if (SelectedBorrowing is null)
        {
            StatusMessage = "Please select an active borrowing to return.";
            IsSuccess = false;
            HasMessage = true;
            return;
        }

        var result = await _api.ReturnEquipmentAsync(SelectedBorrowing.Id);
        StatusMessage = result.Message;
        IsSuccess = result.Success;
        HasMessage = true;

        if (result.Success)
        {
            await LoadBorrowingsAsync();
        }
    }
}