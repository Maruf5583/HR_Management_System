using Hrms.Settings.Application.Models;
using Hrms.Shared.Primitives;

namespace Hrms.Settings.Application.Services;

public interface ISettingsService
{
    Task<IReadOnlyList<SettingDto>> GetAllSettingsAsync(CancellationToken cancellationToken = default);
    /// <summary>Adds or updates single settings that have no field of their own on the settings form.</summary>
    Task SetValuesAsync(IReadOnlyDictionary<string, string> values, CancellationToken cancellationToken = default);
    Task<Result> UpdateSettingsAsync(UpdateSettingsCommand command, CancellationToken cancellationToken = default);
}
