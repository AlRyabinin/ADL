using AdlpdsConfig.Infrastructure;
using CommunityToolkit.Mvvm.Input;

namespace AdlpdsConfig.ViewModels;

/// <summary>Подсказка вместо главного окна, если подключение к БД ещё не настроено.</summary>
public sealed partial class ConfigMissingViewModel : WindowViewModelBase
{
    public override string Title => "Требуется настройка";

    public string Text =>
        "Конфигурация не найдена.\n\n" +
        "Запустите приложение-конфигуратор AdlpDBConfigurator, " +
        "чтобы настроить подключение к базе данных, после чего запустите " +
        "это приложение снова.";

    [RelayCommand]
    private void Ok() => Close(true);
}
