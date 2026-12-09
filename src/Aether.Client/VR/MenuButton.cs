namespace Aether.Client.VR
{
    public enum MenuButtonAction { None, Toggle, Open, Close }

    /// <summary>
    /// Turns the open button into menu actions. Normally one press toggles the menu. With
    /// hold to open, pressing opens it and letting go closes it.
    /// </summary>
    public sealed class MenuButton
    {
        private bool _was;

        public MenuButtonAction Update(bool held, bool holdToOpen)
        {
            var pressed = held && !_was;
            var released = !held && _was;
            _was = held;
            if (pressed) return holdToOpen ? MenuButtonAction.Open : MenuButtonAction.Toggle;
            if (released && holdToOpen) return MenuButtonAction.Close;
            return MenuButtonAction.None;
        }
    }
}
