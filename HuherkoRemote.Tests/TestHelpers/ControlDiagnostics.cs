using System;
using System.Collections;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Forms;

namespace HuherkoRemote.Tests.TestHelpers
{
    /// <summary>
    /// Describes a control and the <see cref="ToolTip"/> objects tied to its handle, for the report of a
    /// UI thread exception. It reads private WinForms state by reflection and says "unavailable" when the
    /// framework no longer has it. It never creates a handle.
    /// </summary>
    internal static class ControlDiagnostics
    {
        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;

        public static string Describe(Control control)
        {
            StringBuilder text = new();
            text.AppendLine($"Control {Identify(control)} '{control.Name}': disposed={control.IsDisposed}, "
                            + $"disposing={control.Disposing}, handleCreated={control.IsHandleCreated}, "
                            + $"recreatingHandle={control.RecreatingHandle}, visible={control.Visible}");
            DescribeHandleCreatedSubscribers(control, text);

            foreach (FieldInfo field in control.GetType().GetFields(InstanceFields | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType == typeof(ToolTip))
                    text.AppendLine($"  field {field.Name}: {DescribeToolTip((ToolTip)field.GetValue(control))}");
            }

            return text.ToString();
        }

        private static void DescribeHandleCreatedSubscribers(Control control, StringBuilder text)
        {
            FieldInfo keyField = typeof(Control).GetField("s_handleCreatedEvent", BindingFlags.Static | BindingFlags.NonPublic);
            PropertyInfo eventsProperty = typeof(Component).GetProperty("Events", InstanceFields);
            if (keyField == null || eventsProperty == null)
            {
                text.AppendLine("  HandleCreated subscribers: unavailable");
                return;
            }

            EventHandlerList events = (EventHandlerList)eventsProperty.GetValue(control);
            Delegate handlers = events[keyField.GetValue(null)];
            if (handlers == null)
            {
                text.AppendLine("  HandleCreated subscribers: none");
                return;
            }

            foreach (Delegate handler in handlers.GetInvocationList())
            {
                string target = handler.Target switch
                {
                    null => "(static)",
                    ToolTip toolTip => DescribeToolTip(toolTip),
                    object other => Identify(other)
                };
                text.AppendLine($"  HandleCreated subscriber: {handler.Method.DeclaringType?.Name}.{handler.Method.Name} on {target}");
            }
        }

        private static string DescribeToolTip(ToolTip toolTip)
        {
            if (toolTip == null)
                return "null";

            return $"{Identify(toolTip)} [{Field(toolTip, "_window", value => $"_window is null: {value == null}")}; "
                   + $"{Field(toolTip, "_tools", value => $"_tools.Count: {(value as ICollection)?.Count}")}; "
                   + $"{Field(toolTip, "_topLevelControl", value => $"_topLevelControl: {Identify(value)}")}]";
        }

        private static string Field(ToolTip toolTip, string name, Func<object, string> format)
        {
            FieldInfo field = typeof(ToolTip).GetField(name, InstanceFields);
            return field == null ? $"{name}: unavailable" : format(field.GetValue(toolTip));
        }

        private static string Identify(object instance) =>
            instance == null ? "null" : $"{instance.GetType().Name} #{RuntimeHelpers.GetHashCode(instance):x8}";
    }
}
