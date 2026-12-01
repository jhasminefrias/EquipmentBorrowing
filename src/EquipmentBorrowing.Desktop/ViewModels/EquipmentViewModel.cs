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

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private bool hasUnknownOutcome;

    public EquipmentViewModel(IApiClient api)
    {
        _api = api;
        _ = RefreshAllAsync();
    }

    [RelayCommand]
    public async Task RefreshAllAsync()
    {
        IsLoading = true;
        try
        {
            await LoadEquipmentAsync();
            await LoadStudentsAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public async Task LoadEquipmentAsync()
    {
        try
        {
            var items = await _api.GetEquipmentAsync();
            EquipmentItems.Clear();
            foreach (var item in items)
            {
                EquipmentItems.Add(item);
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
            StatusMessage = $"Unable to load equipment: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task LoadStudentsAsync()
    {
        try
        {
            var list = await _api.GetStudentsAsync();
            Students.Clear();
            foreach (var student in list)
            {
                Students.Add(student);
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
            StatusMessage = $"Unable to load students: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task BorrowAsync()
    {
        HasMessage = false;
        HasUnknownOutcome = false;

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

        IsLoading = true;
        try
        {
            DateOnly returnDate = DateOnly.FromDateTime(ExpectedReturnDate?.DateTime ?? DateTime.Today.AddDays(7));
            ApiOperationResult result = await _api.BorrowEquipmentAsync(SelectedStudent.Id, SelectedEquipment.Id, returnDate);

            StatusMessage = result.Message;
            IsSuccess = result.Success;
            HasMessage = true;
            HasUnknownOutcome = result.Outcome == ApiOutcomeKind.UnknownOutcome;

            if (result.Success)
            {
                await LoadEquipmentAsync();
                await LoadStudentsAsync();
            }
            else if (result.Outcome == ApiOutcomeKind.UnknownOutcome)
            {
                // Do not retry mutation; try a read-only refresh so staff can inspect fresh state
                try
                {
                    var items = await _api.GetEquipmentAsync();
                    EquipmentItems.Clear();
                    foreach (var item in items)
                    {
                        EquipmentItems.Add(item);
                    }
                }
                catch
                {
                    // Keep unknown outcome warning intact if refresh also cannot reach API
                }
            }
        }
        finally
        {
            IsLoading = false;
        }
    }
}
