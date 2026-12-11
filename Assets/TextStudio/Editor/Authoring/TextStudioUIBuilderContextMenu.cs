using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    /// <summary>
    /// Adds Text Studio actions to UI Builder's canvas context menu for Labels and other text elements. Animate with
    /// Text Studio runs UI Builder's own Add Binding command with the Text Studio type and then opens Edit Binding, so
    /// UI Builder still writes the document; Edit Text Studio Binding opens Edit Binding directly.
    /// </summary>
    [InitializeOnLoad]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class TextStudioUIBuilderContextMenu
    {
        internal const string AnimateActionName = "Animate with Text Studio...";
        internal const string EditActionName = "Edit Text Studio Binding...";
        const string BuilderWindowTypeName = "Unity.UI.Builder.Builder";
        const string BindingWindowTypeName = "Unity.UI.Builder.BuilderBindingWindow";
        const string AddBindingCommand = "Add Binding";
        const string EditBindingCommand = "Edit Binding";
        const string ConfirmButtonName = "button--ok";
        const string TextStudioBindingChoiceSuffix = "/Text Studio Binding";
        const double RetrySeconds = 2d;

        static TextStudioUIBuilderContextMenu()
        {
            EditorWindow.windowFocusChanged += HookFocusedWindow;
            AssemblyReloadEvents.beforeAssemblyReload += Release;
            EditorApplication.delayCall += HookOpenBuilderWindows;
        }

        static void Release()
        {
            EditorWindow.windowFocusChanged -= HookFocusedWindow;
            AssemblyReloadEvents.beforeAssemblyReload -= Release;
        }

        static void HookOpenBuilderWindows()
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
                Hook(window);
        }

        static void HookFocusedWindow()
        {
            Hook(EditorWindow.focusedWindow);
        }

        static void Hook(EditorWindow window)
        {
            if (window != null &&
                string.Equals(window.GetType().FullName, BuilderWindowTypeName, StringComparison.Ordinal))
            {
                Register(window.rootVisualElement);
            }
        }

        // UI Builder stops its element menu event at the canvas element, so the actions join while it trickles down.
        internal static void Register(VisualElement root)
        {
            if (root == null)
                return;

            root.UnregisterCallback<ContextualMenuPopulateEvent>(OnPopulate, TrickleDown.TrickleDown);
            root.RegisterCallback<ContextualMenuPopulateEvent>(OnPopulate, TrickleDown.TrickleDown);
        }

        static void OnPopulate(ContextualMenuPopulateEvent evt)
        {
            // UI Builder selects the canvas element under the pointer and targets its menu at that element.
            if (!(evt.target is TextElement target) || FindHierarchy(target) == null)
                return;

            Binding binding = target.GetBinding("text");
            if (binding == null)
                evt.menu.AppendAction(AnimateActionName, _ => AnimateWithTextStudio(target));
            else if (binding is TextStudioBinding)
                evt.menu.AppendAction(EditActionName, _ => RunFieldCommand(target, EditBindingCommand, null));
            else
                return;

            evt.menu.AppendSeparator();
        }

        // UI Builder's Hierarchy lists the edited document's elements, including ones added since it loaded.
        static BaseTreeView FindHierarchy(VisualElement element)
        {
            VisualElement root = element.panel?.visualTree;
            if (root == null)
                return null;

            BaseTreeView hierarchy = null;
            List<VisualElement> elements = new List<VisualElement>();
            root.Query<BaseTreeView>().ForEach(tree =>
            {
                if (hierarchy == null &&
                    TextStudioUxmlCanvasTarget.TryCollectHierarchyElements(tree, elements, out _) &&
                    elements.Contains(element))
                {
                    hierarchy = tree;
                }
            });
            return hierarchy;
        }

        static void AnimateWithTextStudio(TextElement target)
        {
            RunFieldCommand(target, AddBindingCommand, () =>
                Retry(
                    ConfirmTextStudioBinding,
                    () => Retry(
                        () => target.GetBinding("text") is TextStudioBinding,
                        () => RunFieldCommand(target, EditBindingCommand, null),
                        null),
                    () => ShowGuidance(target, AddBindingCommand)));
        }

        static void RunFieldCommand(TextElement target, string command, Action done)
        {
            DropdownMenu commands = null;
            Retry(
                () =>
                {
                    if (commands == null)
                    {
                        PropertyField textField = FindTextAttributeField(target);
                        if (textField == null)
                            return false;
                        commands = CollectFieldCommands(textField);
                    }

                    DropdownMenuAction action = FindCommand(commands, command);
                    if (action == null)
                    {
                        // A collected menu without the command means the Inspector is not ready yet.
                        if (commands.MenuItems().Count > 0)
                            commands = null;
                        return false;
                    }

                    action.Execute();
                    return true;
                },
                done,
                () => ShowGuidance(target, command));
        }

        // The Inspector shows the element selected in the Hierarchy, which UI Builder selects for its canvas menu.
        static PropertyField FindTextAttributeField(TextElement target)
        {
            BaseTreeView hierarchy = FindHierarchy(target);
            if (hierarchy == null || !Contains(hierarchy.selectedItems, target))
                return null;

            PropertyField match = null;
            int matches = 0;
            target.panel.visualTree.Query<PropertyField>().ForEach(field =>
            {
                if (!TextStudioUIToolkitUxmlAuthoringStore.IsOwnerTextPropertyPath(field.bindingPath))
                    return;
                match = field;
                matches++;
            });
            return matches == 1 ? match : null;
        }

        static bool Contains(IEnumerable<object> items, object item)
        {
            foreach (object candidate in items)
            {
                if (ReferenceEquals(candidate, item))
                    return true;
            }
            return false;
        }

        // The Text attribute row builds UI Builder's binding commands when its context menu is populated.
        static DropdownMenu CollectFieldCommands(VisualElement field)
        {
            DropdownMenu menu = new DropdownMenu();
            using (ContextualMenuPopulateEvent populate = ContextualMenuPopulateEvent.GetPooled(null, menu, field, null))
                field.SendEvent(populate);
            return menu;
        }

        static DropdownMenuAction FindCommand(DropdownMenu menu, string command)
        {
            foreach (DropdownMenuItem item in menu.MenuItems())
            {
                // UI Builder capitalizes these commands differently across Unity versions.
                if (item is DropdownMenuAction action &&
                    action.name.StartsWith(command, StringComparison.OrdinalIgnoreCase))
                {
                    return action;
                }
            }
            return null;
        }

        // Selects the Text Studio type in the Add Binding window and confirms it like the Add Binding button.
        static bool ConfirmTextStudioBinding()
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window == null ||
                    !string.Equals(window.GetType().FullName, BindingWindowTypeName, StringComparison.Ordinal))
                {
                    continue;
                }

                Button confirm = window.rootVisualElement.Q<Button>(ConfirmButtonName);
                foreach (DropdownField dropdown in window.rootVisualElement.Query<DropdownField>().ToList())
                {
                    string choice = dropdown.choices?.Find(option =>
                        option != null && option.EndsWith(TextStudioBindingChoiceSuffix, StringComparison.Ordinal));
                    if (choice == null || confirm == null)
                        continue;

                    if (!string.Equals(dropdown.value, choice, StringComparison.Ordinal))
                        dropdown.value = choice;
                    using (NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled())
                    {
                        submit.target = confirm;
                        confirm.SendEvent(submit);
                    }
                    return true;
                }
            }
            return false;
        }

        static void ShowGuidance(VisualElement target, string command)
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window == null || !ReferenceEquals(window.rootVisualElement.panel, target.panel))
                    continue;

                window.ShowNotification(new GUIContent(
                    "Right-click Text in the Inspector, choose " + command + ", then Text Studio Binding."));
                return;
            }
        }

        static void Retry(Func<bool> attempt, Action done, Action giveUp)
        {
            double deadline = EditorApplication.timeSinceStartup + RetrySeconds;
            EditorApplication.CallbackFunction tick = null;
            tick = () =>
            {
                bool succeeded;
                try
                {
                    succeeded = attempt();
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                    succeeded = false;
                    deadline = 0d;
                }

                if (!succeeded && EditorApplication.timeSinceStartup < deadline)
                    return;

                EditorApplication.update -= tick;
                if (succeeded)
                    done?.Invoke();
                else
                    giveUp?.Invoke();
            };
            EditorApplication.update += tick;
        }
    }
}
