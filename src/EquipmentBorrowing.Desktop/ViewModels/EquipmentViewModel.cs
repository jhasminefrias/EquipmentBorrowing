using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EquipmentBorrowing.Desktop.Services;

namespace EquipmentBorrowing.Desktop.ViewModels;

public partial class EquipmentViewModel : ViewModelBase
{
    private readonly IApiClient _api;

    public ObservableCollection<ApiEquipmentDto> EquipmentItems { get; } = [];
    public ObservableCollection<ApiStudentDto> Students { get; } = [];

    [ObservableProperty]
    private ApiEquipmentDto? selectedEquipment;

    [ObservableProperty]
    private ApiStudentDto? selectedStudent;

    [ObservableProperty]
    private DateTimeOffset? expectedReturnDate = DateTimeOffset.Now.AddDays(7);

    [ObservableProperty]
    private string? statusMessage;

    [ObservableProperty]
    private bool isSuccess;

    [ObservableProperty]
    private bool hasMessage;

    public EquipmentViewModel(IApiClient api)
    {
        _api = api;
        _ = RefreshAllAsync();
    }

    [RelayCommand]
    public async Task RefreshAllAsync()
    {
        await LoadEquipmentAsync();
        await LoadStudentsAsync();
    }

    [RelayCommand]
    public async Task LoadEquipmentAsync()
    {
        try
        {
            EquipmentItems.Clear();
            var items = await _api.GetEquipmentAsync();
            foreach (var item in items)
            {
                EquipmentItems.Add(item);
            }
        }
        catch (Exception ex)
        {
            HasMessage = true;
            IsSuccess = false;
            StatusMessage = $"Unable to load equipment: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task LoadStudentsAsync()
    {
        try
        {
            Students.Clear();
            var list = await _api.GetStudentsAsync();
            foreach (var student in list)
            {
                Students.Add(student);
            }
        }
        catch (Exception ex)
        {
            HasMessage = true;
            IsSuccess = false;
            StatusMessage = $"Unable to load students: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task BorrowAsync()
    {
        HasMessage = false;

        if (SelectedEquipment is null)
        {
            StatusMessage = "Please select an equipment item to borrow.";
            IsSuccess = false;
            HasMessage = true;
            return;
        }

        if (SelectedStudent is null)
        {
            StatusMessage = "Please select a student.";
            IsSuccess = false;
            HasMessage = true;
            return;
        }

        DateOnly returnDate = DateOnly.FromDateTime(ExpectedReturnDate?.DateTime ?? DateTime.Today.AddDays(7));
        var result = await _api.BorrowEquipmentAsync(SelectedStudent.Id, SelectedEquipment.Id, returnDate);

        StatusMessage = result.Message;
        IsSuccess = result.Success;
        HasMessage = true;

        if (result.Success)
        {
            await RefreshAllAsync();
        }
    }
}