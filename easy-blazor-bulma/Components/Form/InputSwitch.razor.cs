using easy_core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;

namespace easy_blazor_bulma;

/// <summary>
/// An input component for toggling boolean values. Supported types are <see cref="bool"/> and nullable <see cref="bool"/>.
/// </summary>
/// <typeparam name="TValue">The bound value type: <see cref="bool"/> or nullable <see cref="bool"/>.</typeparam>
/// <remarks>
/// <para><b>Additional attributes for custom styling and tooltips:</b></para>
/// <list type="bullet">
///   <item><term><c>div-class</c></term><description>Classes added to the outer switch container.</description></item>
///   <item><term><c>label-class</c></term><description>Classes added to the switch label.</description></item>
///   <item><term><c>tooltip-class</c></term><description>Classes added to the tooltip wrapper.</description></item>
///   <item><term><c>data-tooltip</c></term><description>Adds a hover tooltip to the element when not provided via <see cref="DisplayAttribute.Description"/>.</description></item>
/// </list>
/// </remarks>
public partial class InputSwitch<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TValue> : InputBase<TValue>
{
    /// <summary>
    /// Text to display to the right of the switch. Automatically takes <see cref="DisplayAttribute.GetName"/> when available.
    /// </summary>
    [Parameter]
	public string? Label { get; set; }

    /// <summary>
    /// Specifies whether to display the resulting switch in a box.
    /// </summary>
    [Parameter]
	public bool IsBoxed { get; set; } = true;

	/// <summary>
	/// Sets the display mode for a tooltip when present.
	/// </summary>
	/// <remarks>
	/// Tooltips can be added either by using the data-tooltip attribute or if the bound value has a <see cref="DisplayAttribute.GetDescription"/>.
	/// </remarks>
	[Parameter]
	public TooltipOptions TooltipMode { get; set; } = TooltipOptions.Default;

	/// <summary>
	/// Gets or sets the associated <see cref="ElementReference"/>.
	/// <para>
	/// May be <see langword="null"/> if accessed before the component is rendered.
	/// </para>
	/// </summary>
	[DisallowNull]
	public ElementReference? Element { get; private set; }

	private static readonly string[] Filter = ["class", "id", "data-tooltip", "div-class", "label-class", "tooltip-class"];

	private readonly Type UnderlyingType = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);

	private string? Id;
    private string? Tooltip;

    private string MainCssClass => string.Join(' ', "switch", CssClass);

	private string LabelCssClass => string.Join(' ', "is-unselectable", AdditionalAttributes.GetValue("label-class"));

	private string DivCssClass
	{
		get
		{
			var css = "checkbox";

			if (IsBoxed)
				css += " box";

			return string.Join(' ', css, AdditionalAttributes.GetValue("div-class"));
		}
	}

	private string TooltipCssClass
	{
		get
		{
			var css = "";

			if (string.IsNullOrWhiteSpace(Tooltip) == false)
			{
				css += "is-cursor-help";

				if (TooltipMode.HasFlag(TooltipOptions.Top))
					css += " has-tooltip-top";
                else if (TooltipMode.HasFlag(TooltipOptions.Bottom))
                    css += " has-tooltip-bottom";
                else if (TooltipMode.HasFlag(TooltipOptions.Left))
                    css += " has-tooltip-left";
                else if (TooltipMode.HasFlag(TooltipOptions.Right))
                    css += " has-tooltip-right";

				if (TooltipMode.HasFlag(TooltipOptions.HasArrow))
                    css += " has-tooltip-arrow";

                if (TooltipMode.HasFlag(TooltipOptions.AlwaysActive))
                    css += " has-tooltip-active";

                if (TooltipMode.HasFlag(TooltipOptions.Multiline))
					css += " has-tooltip-multiline";
            }

			return string.Join(' ', css, AdditionalAttributes.GetValue("tooltip-class"));
		}
	}

    /// <inheritdoc />
    protected override void OnInitialized()
	{
		// Type checks
		if (UnderlyingType != typeof(bool))
			throw new InvalidOperationException($"Unsupported type param '{UnderlyingType.Name}'. Must be of type bool.");

		// Extract details
		if (string.IsNullOrWhiteSpace(Id))
			Id = AdditionalAttributes.GetValue("id") ?? Guid.NewGuid().ToHtmlId().ToString("N");

		DisplayAttribute? attribute = null;

		if (ValueExpression != null)
			attribute = ValueExpression.GetPropertyAttribute<TValue, DisplayAttribute>();

		if (string.IsNullOrWhiteSpace(Label))
			Label = attribute?.GetName();

		Tooltip = AdditionalAttributes.GetValue("data-tooltip") ?? attribute?.GetDescription();
	}

    /// <inheritdoc/>
    protected override bool TryParseValueFromString(string? value, [MaybeNullWhen(false)] out TValue result, [NotNullWhen(false)] out string? validationErrorMessage)
	{
		throw new NotImplementedException();
	}

	/// <inheritdoc />
	protected override string FormatValueAsString(TValue? value) => value switch
	{
		bool boolValue => boolValue.ToString(),
		_ => string.Empty
	};
}
