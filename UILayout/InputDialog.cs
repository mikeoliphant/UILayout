using System;
using System.Collections.Generic;
using System.Text;

namespace UILayout
{
    public class DialogInput
    {
        public bool WaitForRelease { get; set; }
        public string Text { get; set; }
        public Action Action { get; set; }
        public bool CloseOnInput { get; set; }

        /// <summary>
        /// The dialog's default input (such as Ok): its button has the accent border, and Enter does it (unless an
        /// element with focus, such as a text box, takes Enter).
        /// </summary>
        public bool IsPrimary { get; set; }

        /// <summary>The input Escape does (such as Cancel). With none, Escape does nothing.</summary>
        public bool IsCancel { get; set; }

        /// <summary>
        /// Whether it can be done now (true by default), by its button or its key: an Ok that waits for a name, for example. Can be
        /// changed while the dialog shows.
        /// </summary>
        public bool Enabled
        {
            get { return enabled; }

            set
            {
                enabled = value;

                if (Button != null)
                    Button.Enabled = value;
            }
        }

        bool enabled = true;

        // Its button, once it's in a dialog
        internal TextButton Button { get; set; }

        public DialogInput()
        {
            CloseOnInput = false;
            WaitForRelease = true;
        }
    }

    /// <summary>
    /// A popup dialog: a <see cref="Frame"/> holding its contents over a row of buttons, one for each
    /// <see cref="DialogInput"/>. Centered when shown without an anchor. In the popup style, as all popups
    /// (<see cref="Frame.SetPopupStyle"/>: the accent border, in a soft shadow), setting it apart from what's behind it.
    /// Enter does the primary input (<see cref="DialogInput.IsPrimary"/>), Escape the cancel one
    /// (<see cref="DialogInput.IsCancel"/>). Escape is read directly, without a key mapping, so a plugin editor doesn't
    /// claim it from its host while no dialog is open. Ctrl+C (Cmd+C) copies a dialog's message (<see cref="GetCopyText"/>).
    /// </summary>
    public class InputDialog : Frame, IPopup
    {
        public Action CloseAction { get { return inputStack.CloseAction; } set { inputStack.CloseAction = value; } }

        /// <summary>
        /// Whether everything behind the dialog is dimmed while it shows (true by default), without asking <see cref="Layout.ShowPopup(UIElement)"/>
        /// for it. Set it before showing the dialog.
        /// </summary>
        public bool DimBehind { get; set; } = true;

        public float ButtonSpacing
        {
            get { return inputStack.InputContainer.ChildSpacing; }
            set { inputStack.InputContainer.ChildSpacing = value; }
        }

        public EHorizontalAlignment ButtonAlignment
        {
            get { return inputStack.HorizontalAlignment; }
            set { inputStack.HorizontalAlignment = value; }
        }

        VerticalStack stack;
        UIElementWrapper wrapper;
        protected DialogInputStack inputStack;

        public InputDialog()
            : this(null, null)
        {
        }

        public InputDialog(UIElement contents)
            : this(contents, null)
        {
        }

        public InputDialog(UIElement contents, params DialogInput[] inputs)
        {
            HorizontalAlignment = EHorizontalAlignment.Center;
            VerticalAlignment = EVerticalAlignment.Center;
            SetPopupStyle();

            ContentPadding = new LayoutPadding(12);

            stack = new VerticalStack();
            stack.HorizontalAlignment = EHorizontalAlignment.Stretch;
            stack.VerticalAlignment = EVerticalAlignment.Stretch;

            stack.ChildSpacing = 12;
            Content = stack;

            wrapper = new UIElementWrapper();
            wrapper.HorizontalAlignment = EHorizontalAlignment.Stretch;
            wrapper.VerticalAlignment = EVerticalAlignment.Stretch;
            stack.Children.Add(wrapper);

            wrapper.Child = contents;

            inputStack = new DialogInputStack(this, new HorizontalStack { HorizontalAlignment = EHorizontalAlignment.Center, ChildSpacing = 8, MatchAutoSize = true }, inputs) { HorizontalAlignment = EHorizontalAlignment.Center, VerticalAlignment = EVerticalAlignment.Bottom };
            stack.Children.Add(inputStack);
        }

        public virtual void Opened()
        {
        }

        public override void HandleInput(InputManager inputManager)
        {
            // An element with focus (a text box) has its own input ("TextEnter", by default the same key as "Confirm").
            // Asked before its input: a text box gives up the focus as it takes Enter.
            // A list whose lines can be selected has no use for Enter.
            UIElement focused = Layout.Current.FocusedElement;
            bool confirmIsDialogs = (focused == null) || (focused is SwipeList);

            base.HandleInput(inputManager);

            if (confirmIsDialogs && inputManager.WasPressed("Confirm"))
            {
                inputStack.DoPrimaryInput();

                return;
            }

            if (inputManager.WasPressed("Cancel"))
            {
                inputStack.DoCancelInput();

                return;
            }

            // Not with the right Alt: Windows reports AltGr as Ctrl+Alt
            if ((focused == null) && inputManager.WasPressed("TextCopy") && !inputManager.IsKeyDown(InputKey.RightAlt))
            {
                string text = GetCopyText();

                if (!string.IsNullOrEmpty(text))
                    Layout.Current.SetClipboardText(text);
            }
        }

        /// <summary>
        /// The text Ctrl+C copies while no element has focus, or null for none. By default the contents' text, a line for each text
        /// block (side by side ones on one line), if they are a message: only text and images, in stacks and docks. A dialog with
        /// controls in it copies nothing, unless it overrides this.
        /// </summary>
        protected virtual string GetCopyText()
        {
            StringBuilder text = new StringBuilder();

            return AppendText(wrapper.Child, text, "") ? text.ToString() : null;
        }

        // Adds the element's text, after the separator if there is text before it. False if there's something other than a message in it.
        static bool AppendText(UIElement element, StringBuilder text, string separator)
        {
            if ((element == null) || !element.Visible)
                return true;

            switch (element)
            {
                case TextBlock block:
                    AppendPart(block.Text, text, separator);

                    return true;

                case FittedTextBlock block:
                    // All of it, also when it's shown cut short
                    AppendPart(block.Text, text, separator);

                    return true;

                case StringBuilderTextBlock block:
                    AppendPart(block.StringBuilder.ToString(), text, separator);

                    return true;

                case ImageElement:
                    return true;

                case ListUIElement list:
                    string between = (list is HorizontalStack) ? " " : "\n";

                    // Its first text goes after what's before the list, the others after each other
                    foreach (UIElement child in list.Children)
                    {
                        int length = text.Length;

                        if (!AppendText(child, text, separator))
                            return false;

                        if (text.Length > length)
                            separator = between;
                    }

                    return true;
            }

            Type type = element.GetType();

            if ((type == typeof(UIElementWrapper)) || (type == typeof(NinePatchWrapper)))
                return AppendText(((UIElementWrapper)element).Child, text, separator);

            // Empty space; anything else is a control
            return type == typeof(UIElement);
        }

        static void AppendPart(string part, StringBuilder text, string separator)
        {
            if (string.IsNullOrEmpty(part))
                return;

            if (text.Length > 0)
                text.Append(separator);

            text.Append(part);
        }

        public void SetContents(UIElement contents)
        {
            wrapper.Child = contents;
        }

        public void AddInput(DialogInput input)
        {
            inputStack.AddInput(input);
        }

        public virtual void Exit()
        {
            if (CloseAction != null)
            {
                CloseAction();
            }
        }
    }

    public class DialogInputStack : UIElementWrapper
    {
        public Action CloseAction { get; set; }

        public ListUIElement InputContainer { get; private set; }

        IPopup hostElement;
        List<DialogInput> inputs = new List<DialogInput>();
        int selectedInput = 0;

        public DialogInputStack(IPopup hostElement, ListUIElement inputContainer, params DialogInput[] inputs)
        {
            this.hostElement = hostElement;
            this.InputContainer = inputContainer;

            Child = inputContainer;

            if (inputs != null)
            {
                foreach (DialogInput input in inputs)
                {
                    AddInput(input);
                }
            }
        }

        public void AddInput(DialogInput input)
        {
            inputs.Add(input);

            TextButton button = new TextButton(input.Text)
            {
                Primary = input.IsPrimary,
                Enabled = input.Enabled
            };

            input.Button = button;

            Action action = delegate { DoAction(input); };

            if (input.WaitForRelease)
                button.ClickAction = action;
            else
                button.PressAction = action;

            InputContainer.Children.Add(button);

            SelectInput(0);
        }

        public void SelectInput(int pos)
        {
            selectedInput = pos;
        }

        /// <summary>Does the primary input (<see cref="DialogInput.IsPrimary"/>), if there is one.</summary>
        public bool DoPrimaryInput()
        {
            foreach (DialogInput input in inputs)
            {
                if (input.IsPrimary)
                    return DoAction(input);
            }

            return false;
        }

        /// <summary>Does the cancel input (<see cref="DialogInput.IsCancel"/>), if there is one.</summary>
        public bool DoCancelInput()
        {
            foreach (DialogInput input in inputs)
            {
                if (input.IsCancel)
                    return DoAction(input);
            }

            return false;
        }

        bool DoAction(DialogInput input)
        {
            if (!input.Enabled)
                return false;

            bool handled = false;

            if (input.CloseOnInput)
            {
                if ((hostElement != null) && (hostElement.CloseAction != null))
                    hostElement.CloseAction();

                handled = true;
            }

            if (input.Action != null)
            {
                input.Action();

                handled = true;
            }

            return handled;
        }
    }
}
