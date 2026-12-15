using System.Windows.Forms;

namespace ShadowClip
{
    // The recorder checks one virtual key in the window + audio mode. No hotkey
    // registration or input hook is needed for push-to-talk.
    internal static class PushToTalk
    {
        internal const Keys Default=Keys.X;

        internal static bool IsValid(Keys key)
        {
            if((key>=Keys.A&&key<=Keys.Z)||(key>=Keys.D0&&key<=Keys.D9)||
               (key>=Keys.NumPad0&&key<=Keys.Divide&&key!=Keys.Separator)||
               (key>=Keys.F1&&key<=Keys.F24)||(key>=Keys.PageUp&&key<=Keys.Down))
                return true;
            switch(key)
            {
                case Keys.Space: case Keys.CapsLock: case Keys.Insert:
                case Keys.MButton: case Keys.XButton1: case Keys.XButton2:
                case Keys.OemMinus: case Keys.Oemplus: case Keys.Oemcomma:
                case Keys.OemPeriod: case Keys.OemQuestion: case Keys.Oemtilde:
                case Keys.OemOpenBrackets: case Keys.OemCloseBrackets:
                case Keys.OemSemicolon: case Keys.OemQuotes: case Keys.OemPipe:
                    return true;
                default: return false;
            }
        }

        internal static bool Conflicts(Keys key,Keys hotkey)
        {
            // Ctrl+V also presses V, so a voice key must not be the main key
            // of a recording/scene shortcut, even one that uses modifiers.
            return key!=Keys.None && (hotkey&Keys.KeyCode)==key;
        }

        internal static string Name(Keys key)
        {
            if(key>=Keys.A&&key<=Keys.Z)
                return key+" ("+"ФИСВУАПРШОЛДЬТЩЗЙКЫЕГМЦЧНЯ"[(int)key-(int)Keys.A]+")";
            if(key>=Keys.D0&&key<=Keys.D9)return ((int)key-(int)Keys.D0).ToString();
            if(key>=Keys.NumPad0&&key<=Keys.NumPad9)return "Num "+((int)key-(int)Keys.NumPad0);
            switch(key)
            {
                case Keys.MButton: return "Колесо мыши";
                case Keys.XButton1: return "Мышь 4";
                case Keys.XButton2: return "Мышь 5";
                case Keys.Space: return "Пробел";
                case Keys.CapsLock: return "Caps Lock";
                case Keys.PageUp: return "Page Up";
                case Keys.PageDown: return "Page Down";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Multiply: return "Num *";
                case Keys.Divide: return "Num /";
                case Keys.Subtract: return "Num −";
                case Keys.Add: return "Num +";
                case Keys.Decimal: return "Num .";
                case Keys.OemMinus: return "−";
                case Keys.Oemplus: return "=";
                case Keys.Oemtilde: return "` (Ё)";
                case Keys.OemOpenBrackets: return "[ (Х)";
                case Keys.OemCloseBrackets: return "] (Ъ)";
                case Keys.OemSemicolon: return "; (Ж)";
                case Keys.OemQuotes: return "' (Э)";
                case Keys.Oemcomma: return ", (Б)";
                case Keys.OemPeriod: return ". (Ю)";
                case Keys.OemQuestion: return "/";
                case Keys.OemPipe: return "\\";
                default: return key.ToString();
            }
        }
    }
}
