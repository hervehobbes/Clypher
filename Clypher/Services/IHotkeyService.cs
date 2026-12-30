namespace Clypher.Services;

public interface IHotkeyService
{
    event EventHandler? HotkeyPressed;

    bool Register();
    void Unregister();
    bool Reregister(uint modifiers, uint virtualKey);
}
