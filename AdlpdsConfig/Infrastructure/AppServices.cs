namespace AdlpdsConfig.Infrastructure;

/// <summary>
/// Точка сборки зависимостей приложения. Приложение небольшое, поэтому вместо DI-контейнера
/// достаточно одного набора общих сервисов, который ViewModel получают через конструкторы.
/// </summary>
internal static class AppServices
{
    public static IDialogService Dialogs { get; } = new DialogService();
}
