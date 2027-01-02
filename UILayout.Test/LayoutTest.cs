using System;
using System.Collections.Generic;
using System.Linq;

namespace UILayout.Test
{
    /// <summary>
    /// The test apps' layout: UILayout's controls, in outlined sections, all drawn from the layout's theme.
    /// </summary>
    public class LayoutTest : Dock
    {
        // The rows' labels are all as wide as this one
        const string WidestLabel = "Long drop-down";

        // And in the text section, in the narrow column, as this one
        const string WidestTextLabel = "Fitted path";

        const int Spacing = 8;
        const int LeftColumnWidth = 280;

        Frame spaceFrame;
        FittedTextBlock choiceText;
        DropDown<string> colorDropDown;
        CheckList<string> fruitList;
        TextBox nameBox;
        Slider levelSlider;

        /// <summary>For WindowCheck, which types in it.</summary>
        internal TextBox NameBox => nameBox;

        public LayoutTest()
        {
            UITheme theme = Layout.Current.Theme;

            BackgroundColor = theme.Background;
            Padding = 10;

            // Two columns: popups and tabs on the left, the input controls and drag and drop on the right.
            HorizontalStack columns = new HorizontalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                ChildSpacing = Spacing
            };
            Children.Add(columns);

            VerticalStack left = new VerticalStack()
            {
                DesiredWidth = LeftColumnWidth,
                VerticalAlignment = EVerticalAlignment.Stretch,
                ChildSpacing = Spacing
            };
            columns.Children.Add(left);

            VerticalStack right = new VerticalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                ChildSpacing = Spacing
            };
            columns.Children.Add(right);

            left.Children.Add(CreatePopupSection());

            right.Children.Add(CreateInputSection());
            right.Children.Add(CreateDragDropSection());
            right.Children.Add(CreateIconSection());
            right.Children.Add(Section(Header("Lines"), new LinesTest()));

            TabPanel tabPanel = new TabPanel();

            tabPanel.AddTab("Tab 1", new TextBlock("This is tab 1"));
            tabPanel.AddTab("Tab 2", new TextBlock("This is tab 2"));
            tabPanel.AddTab("Tab 3", new TextBlock("This is tab 3"));

            left.Children.Add(Section(Header("Tabs"), tabPanel));

            left.Children.Add(CreateScaleSection());

            left.Children.Add(CreateTextSection());
        }

        // The layout's zoom (Layout.Scale) while it runs, in the image densities' steps: images switch density and
        // everything is laid out again
        UIElement CreateScaleSection()
        {
            HorizontalStack buttons = new HorizontalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                ChildSpacing = 4
            };

            // On: the scale in use
            List<(TextToggleButton Button, float Scale)> scaleButtons = new List<(TextToggleButton, float)>();

            foreach (float scale in Layout.ScaleSteps)
            {
                string text = scale.ToString(System.Globalization.CultureInfo.InvariantCulture) + "x";

                TextToggleButton button = new TextToggleButton(text, text)
                {
                    HorizontalAlignment = EHorizontalAlignment.Stretch
                };

                button.SetPressed(Layout.Current.Scale == scale);

                scaleButtons.Add((button, scale));
                buttons.Children.Add(button);
            }

            foreach ((TextToggleButton button, float scale) in scaleButtons)
            {
                button.ClickAction = () =>
                {
                    Layout.Current.Scale = scale;

                    foreach ((TextToggleButton other, float otherScale) in scaleButtons)
                        other.SetPressed(otherScale == scale);
                };
            }

            return Section(Header("Scale"), buttons);
        }

        // Some of the icons UILayout comes with (Icons)
        UIElement CreateIconSection()
        {
            HorizontalStack buttons = new HorizontalStack()
            {
                ChildSpacing = 4
            };

            (string Icon, string Name)[] icons = { (Icons.FileOpen, "File Open"), (Icons.FileSave, "File Save"), (Icons.Play, "Play"),
                (Icons.Stop, "Stop"), (Icons.Edit, "Edit"), (Icons.Delete, "Delete"), (Icons.Settings, "Settings") };

            foreach ((string icon, string name) in icons)
            {
                buttons.Children.Add(new ImageButton(icon)
                {
                    ToolTip = name,
                    ClickAction = () => Layout.Current.ShowContinuePopup("You clicked the " + name + " button")
                });
            }

            return Section(Header("Icons"), buttons);
        }

        // Buttons that open UILayout's popups, one under the other.
        UIElement CreatePopupSection()
        {
            VerticalStack buttons = new VerticalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                ChildSpacing = 4
            };

            InputDialog dialog = new InputDialog(new TextBlock { Text = "Do you want to?" });

            dialog.AddInput(new DialogInput { Text = "Ok", CloseOnInput = true, IsPrimary = true });
            dialog.AddInput(new DialogInput { Text = "Cancel", CloseOnInput = true, IsCancel = true });

            // Side by side, sharing the width
            HorizontalStack dialogButtons = new HorizontalStack()
            {
                ChildrenEqualSize = true,
                ChildSpacing = 4
            };

            dialogButtons.Children.Add(new TextButton("Input Dialog", () => Layout.Current.ShowPopup(dialog))
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch
            });

            dialogButtons.Children.Add(new TextButton("About", () => Layout.Current.ShowPopup(new AboutDialog("UILayout Test",
                typeof(LayoutTest).Assembly, "Copyright (c) Mike Oliphant", "https://github.com/mikeoliphant/UILayout")))
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch
            });

            buttons.Children.Add(dialogButtons);

            List<MenuItem> menuItems = new List<MenuItem>
            {
                new ContextMenuItem { Text = "Item 1" },
                new ContextMenuItem { Text = "Item 2"},
                new ContextMenuItem { Text = "Item 3 longer"}
            };

            Menu menu = new Menu(menuItems);

            TextButton menuButton = new TextButton("Popup Menu");
            menuButton.ClickAction = () => Layout.Current.ShowPopup(menu, menuButton.ContentBounds.Center);

            buttons.Children.Add(menuButton);

            UIElement swipeStack = CreateSwipeList();

            // A list to pick from: a click outside it closes it
            buttons.Children.Add(new TextButton("Swipe List", () => Layout.Current.ShowPopup(swipeStack,
                closeOnOutsideClick: true)));

            UIElement splitPanels = CreateSplitPanels();

            buttons.Children.Add(new TextButton("Split Panels", () => Layout.Current.ShowPopup(splitPanels,
                closeOnOutsideClick: true)));

            buttons.Children.Add(new TextButton("Text Input", () =>
                Layout.Current.ShowTextInputPopup("Enter text:",
                    str => Layout.Current.ShowContinuePopup("You entered: " + str))));

            FileSelector fileSelector = new FileSelector("File Selection:", canCreateFolders: false)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch
            };

            fileSelector.SetRootPath(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            fileSelector.FileAction = delegate (string filePath)
            {
                Layout.Current.ShowContinuePopup("Path Selected:\n\n" + filePath);
            };

            buttons.Children.Add(new TextButton("File Selection", () => Layout.Current.ShowPopup(fileSelector)));

            InputDialog fileRows = CreateFileRowDialog();

            buttons.Children.Add(new TextButton("Native File Selection", () => Layout.Current.ShowPopup(fileRows)));

            buttons.Children.Add(new TextButton("Native File Save", () =>
            {
                string path = Layout.Current.GetSaveFile(textFiles, "Test.txt", "Text Files", "txt");

                Layout.Current.ShowContinuePopup("Path Selected:\n\n" + (path ?? "None"));
            }));

            buttons.Children.Add(new TextButton("Show Clipboard Text", () =>
                Layout.Current.ShowContinuePopup(Layout.Current.GetClipboardText() ?? "No text on the clipboard")));

            foreach (UIElement button in buttons.Children)
                button.HorizontalAlignment = EHorizontalAlignment.Stretch;

            return Section(Header("Popups"), buttons);
        }

        // Shared by the row for a file and the save dialog: each starts where the other was last
        readonly FolderMemory textFiles = new FolderMemory { Default = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };

        // A file's path and a folder's, typed or chosen in the system's dialogs
        InputDialog CreateFileRowDialog()
        {
            const float LabelWidth = 60;

            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

            VerticalStack rows = new VerticalStack()
            {
                DesiredWidth = 500,
                ChildSpacing = 8
            };

            rows.Children.Add(new FileRow("File:", null, "Text Files", "txt")
            {
                LabelWidth = LabelWidth,
                Memory = textFiles
            });

            rows.Children.Add(new FileRow("Folder:", documents, null, null)
            {
                LabelWidth = LabelWidth
            });

            return new InputDialog(rows, new DialogInput { Text = "Close", CloseOnInput = true, IsPrimary = true, IsCancel = true });
        }

        // A list with a scroll bar, in a frame; choosing an item closes it.
        UIElement CreateSwipeList()
        {
            HorizontalStack swipeStack = new HorizontalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                ChildSpacing = 4
            };

            SwipeList swipeList = new SwipeList()
            {
                DesiredHeight = 200,
                DesiredWidth = 120
            };
            swipeStack.Children.Add(swipeList);

            var scrollBar = new VerticalScrollBarWithArrows()
            {
                VerticalAlignment = EVerticalAlignment.Stretch,
            };

            swipeStack.Children.Add(scrollBar);

            swipeList.SetScrollBar(scrollBar.ScrollBar);

            List<string> items = new List<string>();

            for (int i = 0; i < 30; i++)
            {
                items.Add("Item " + i);
            }

            swipeList.Items = items;

            // A popup's frame (the accent border, as all popups'), centered
            PopupWrapper popup = new PopupWrapper(swipeStack)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center
            };

            swipeList.SelectAction = delegate (int item)
            {
                Layout.Current.ClosePopup(popup);
            };

            return popup;
        }

        // Two lists side by side, the right one above a third: dividers to drag between them
        UIElement CreateSplitPanels()
        {
            // Their lines can be selected and copied
            SwipeList upper = CreateList("Drag Select");

            upper.LineSelection = ELineSelection.Drag;

            SwipeList lower = CreateList("Shift-Drag Select");

            lower.LineSelection = ELineSelection.ShiftDrag;

            VerticalSplitPanel right = new VerticalSplitPanel(upper, lower);

            HorizontalSplitPanel panels = new HorizontalSplitPanel(CreateList("Left"), right)
            {
                DefaultShare = 0.4f,
                DesiredWidth = 400,
                DesiredHeight = 300
            };

            return new PopupWrapper(panels)
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center
            };
        }

        static SwipeList CreateList(string name)
        {
            return new SwipeList()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch,
                Items = Enumerable.Range(1, 30).Select(i => name + " " + i).ToList()
            };
        }

        // The input controls, with what they're set to.
        UIElement CreateInputSection()
        {
            UITheme theme = Layout.Current.Theme;

            colorDropDown = new DropDown<string>();
            string[] colors = { "Red", "Orange", "Yellow", "Green", "Blue", "Indigo", "Violet", "Black", "White",
                "A color with a much longer name than the others" };

            colorDropDown.SetItems(colors.Select(c => (c, c)), select: 4);
            colorDropDown.SelectAction = ShowChoices;

            // Many items, for its list's scroll bar
            DropDown<int> longDropDown = new DropDown<int>();

            longDropDown.SetItems(Enumerable.Range(0, 128).Select(i => ("Item " + i, i)), select: 64);

            fruitList = new CheckList<string>()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Stretch
            };
            string[] fruits = { "Apples", "Bananas", "Cherries", "Dates", "Elderberries", "Figs" };

            fruitList.SetItems(fruits.Select(f => (f, f)), new[] { "Bananas" });
            fruitList.CheckAction = ShowChoices;

            Frame fruitFrame = new Frame(fruitList)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                DesiredHeight = 4 * 29
            };

            // The buttons are as high as the tallest of them, and the frame stretches to the row
            HorizontalStack buttons = new HorizontalStack()
            {
                MatchAutoSize = true,
                ChildSpacing = Spacing
            };

            // Off: the two buttons after it are disabled
            TextToggleButton enableButton = new TextToggleButton("On", "Off");

            enableButton.SetPressed(true);

            TextButton primaryButton = new TextButton("Primary") { Primary = true };

            ImageButton arrowButton = new ImageButton(theme.ScrollUpArrow);

            enableButton.ClickAction = () =>
            {
                primaryButton.Enabled = enableButton.IsPressed;
                arrowButton.Enabled = enableButton.IsPressed;
            };

            buttons.Children.Add(enableButton);
            buttons.Children.Add(primaryButton);
            buttons.Children.Add(arrowButton);

            spaceFrame = new Frame(new TextBlock("Space")
            {
                HorizontalAlignment = EHorizontalAlignment.Center,
                VerticalAlignment = EVerticalAlignment.Center,
                Margin = (6, 0)
            })
            {
                VerticalAlignment = EVerticalAlignment.Stretch
            };
            buttons.Children.Add(spaceFrame);

            Layout.Current.InputManager.AddMapping("SpacePressed", new KeyMapping(InputKey.Space));

            nameBox = new TextBox(64)
            {
                EnterAction = ShowChoices
            };
            nameBox.SetText("Type here");

            levelSlider = new Slider()
            {
                ValueChanged = ShowChoices
            };

            choiceText = new FittedTextBlock()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Center,
                TextColor = theme.MutedText
            };

            ShowChoices();

            return Section(Header("Input controls"), Row("Drop-down", colorDropDown), Row("Long drop-down", longDropDown),
                Row("Check list", fruitFrame),
                Row("Buttons", buttons), Row("Text box", nameBox), Row("Slider", levelSlider),
                Row("Chosen", choiceText));
        }

        void ShowChoices()
        {
            string chosenFruit = (fruitList.Checked.Count > 0) ? string.Join(", ", fruitList.Checked) : "no fruit";

            // Stretched, the text block's size doesn't change: setting the text redraws it, with nothing to lay out
            choiceText.Text = colorDropDown.Value + "; " + chosenFruit + "; " + nameBox.GetText() + "; " +
                ((int)Math.Round(levelSlider.Value * 100)).ToString() + "%";
        }

        UIElement CreateDragDropSection()
        {
            HorizontalStack dragDropStack = new HorizontalStack()
            {
                ChildSpacing = 2
            };

            ListUIDragDropHandler dragDropHander = new ListUIDragDropHandler()
            {
                ListElement = dragDropStack,
                DragType = typeof(Frame),
                InternalOnly = true
            };

            dragDropStack.DragDropHandler = dragDropHander;

            for (int i = 0; i < 5; i++)
            {
                dragDropStack.Children.Add(new Frame(new TextBlock("Drag " + (i + 1).ToString())
                {
                    Margin = new LayoutPadding(6, 2)
                })
                {
                    HorizontalAlignment = EHorizontalAlignment.Left,
                    VerticalAlignment = EVerticalAlignment.Top
                });
            }

            return Section(Header("Drag and drop"), dragDropStack);
        }

        // The theme's two fonts, and text cut short with "..." where it doesn't fit.
        UIElement CreateTextSection()
        {
            UITheme theme = Layout.Current.Theme;

            TextBlock mainText = new TextBlock("The quick fox")
            {
                VerticalAlignment = EVerticalAlignment.Center
            };

            TextBlock smallText = new TextBlock("The quick fox")
            {
                TextFont = theme.SmallFont,
                VerticalAlignment = EVerticalAlignment.Center
            };

            // Takes the room the other rows leave, so the window isn't widened for the whole text
            FittedTextBlock fittedText = new FittedTextBlock()
            {
                Text = "A long line of text that is cut short with an ellipsis when there isn't room for all of it",
                RequestTextWidth = false,
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Center
            };

            FittedTextBlock fittedPath = new FittedTextBlock()
            {
                Text = "C:\\Users\\Someone\\Documents\\Recordings\\Guitar\\A path that keeps its end, the file name.wav",
                CutPosition = ETextCutPosition.Start,
                RequestTextWidth = false,
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                VerticalAlignment = EVerticalAlignment.Center
            };

            return Section(Header("Text"), Row("Font", mainText, WidestTextLabel), Row("Small font", smallText, WidestTextLabel),
                Row("Fitted", fittedText, WidestTextLabel), Row(WidestTextLabel, fittedPath, WidestTextLabel));
        }

        // An outlined group of rows.
        static Section Section(params UIElement[] rows)
        {
            VerticalStack stack = new VerticalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                ChildSpacing = 4
            };

            foreach (UIElement row in rows)
                stack.Children.Add(row);

            return new Section(stack)
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch
            };
        }

        static TextBlock Header(string text)
        {
            return new TextBlock(text)
            {
                TextColor = Layout.Current.Theme.MutedText,
                Margin = new LayoutPadding(6, 0, 0, 2)
            };
        }

        // A label, then the content taking the rest of the row.
        static HorizontalStack Row(string label, UIElement content, string widestLabel = WidestLabel)
        {
            HorizontalStack row = new HorizontalStack()
            {
                HorizontalAlignment = EHorizontalAlignment.Stretch,
                ChildSpacing = Spacing
            };

            Layout.Current.Theme.Font.MeasureString(widestLabel, out float labelWidth, out _);

            row.Children.Add(new TextBlock(label)
            {
                VerticalAlignment = EVerticalAlignment.Center,
                DesiredWidth = labelWidth,
                Margin = new LayoutPadding(6, 0, 0, 0)
            });

            if (content.HorizontalAlignment is not (EHorizontalAlignment.Auto or EHorizontalAlignment.Left))
                content.HorizontalAlignment = EHorizontalAlignment.Stretch;

            row.Children.Add(content);

            return row;
        }

        public override void HandleInput(InputManager inputManager)
        {
            base.HandleInput(inputManager);

            if (inputManager.WasPressed("SpacePressed"))
                spaceFrame.FillColor = Layout.Current.Theme.Active;

            if (inputManager.WasReleased("SpacePressed"))
                spaceFrame.FillColor = Layout.Current.Theme.Surface;
        }
    }
}
