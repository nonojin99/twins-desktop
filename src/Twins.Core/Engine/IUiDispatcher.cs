namespace Twins.Core;

public interface IUiDispatcher
{
    Task InvokeAsync(Action action);

    bool CheckAccess();

    void Post(Action action);
}
