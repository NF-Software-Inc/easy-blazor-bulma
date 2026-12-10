using easy_core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;

namespace easy_blazor_bulma;

/// <summary>
/// An input component for editing duration values. Supported types are <see cref="TimeSpan"/> and <see cref="TimeOnly"/>.
/// </summary>
/// <typeparam name="TValue"></typeparam>
/// <remarks>
/// There are 2 additional attributes that can be used: datetimepicker-class and icon-class. Each of which apply CSS classes to the resulting elements as per their names.
/// </remarks>
public partial class InputDuration<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TValue> : EasyInputBase<TValue>, IAsyncDisposable
{
	/// <summary>
	/// The number of days to adjust by when the up or down arrows are clicked.
	/// </summary>
	[Parameter]
	[Range(1, 365)]
	public int StepDays { get; set; } = 1;

	/// <summary>
	/// The number of hours to adjust by when the up or down arrows are clicked.
	/// </summary>
	[Parameter]
	[Range(1, 24)]
	public int StepHours { get; set; } = 1;

	/// <summary>
	/// The number of minutes to adjust by when the up or down arrows are clicked.
	/// </summary>
	[Parameter]
	[Range(1, 60)]
	public int StepMinutes { get; set; } = 5;

	/// <summary>
	/// The number of seconds to adjust by when the up or down arrows are clicked.
	/// </summary>
	[Parameter]
	[Range(1, 60)]
	public int StepSeconds { get; set; } = 15;

	/// <summary>
	/// The number of milliseconds to adjust by when the up or down arrows are clicked.
	/// </summary>
	[Parameter]
	[Range(1, 1_000)]
	public int StepMilliseconds { get; set; } = 100;

	/// <summary>
	/// An icon to display within the input.
	/// </summary>
	[Parameter]
	public string? Icon { get; set; } = "timer";

	/// <summary>
	/// An icon to reset the input.
	/// </summary>
	[Parameter]
	public string? ResetIcon { get; set; } = "close";

	/// <summary>
	/// Applies styles to the input according to the selected options.
	/// </summary>
	[Parameter]
	public InputStatus DisplayStatus { get; set; }

	/// <summary>
	/// A standard or custom format string used for the main textbox while it does not have focus.
	/// </summary>
	/// <remarks>
	/// <see href="https://learn.microsoft.com/en-us/dotnet/standard/base-types/formatting-types">Formatting Documentation</see>
	/// </remarks>
	[Parameter]
	public string? DisplayFormat { get; set; }

	/// <summary>
	/// An optional function to apply custom formatting to the main textbox while it does not have focus. Takes precedence over <see cref="DisplayFormat"/>.
	/// </summary>
	[Parameter]
	public Func<TValue?, string?>? Formatter { get; set; }

	/// <summary>
	/// The culture to use when formatting and parsing values.
	/// </summary>
	[Parameter]
	public CultureInfo? Culture { get; set; }

	/// <summary>
	/// The configuration options to apply to the component.
	/// </summary>
	[Parameter]
	public InputDurationOptions Options { get; set; } =
		InputDurationOptions.ClickPopout |
		InputDurationOptions.PopoutBottom |
		InputDurationOptions.PopoutLeft |
		InputDurationOptions.ShowResetButton |
		InputDurationOptions.UpdateOnPopoutChange |
		InputDurationOptions.UseAutomaticStatusColors |
		InputDurationOptions.ShowHours |
		InputDurationOptions.ShowMinutes |
		InputDurationOptions.ShowSeconds |
		InputDurationOptions.ValidateTextInput;

	/// <summary>
	/// Specifies whether the up and down arrow keys should be used to update time picker input values.
	/// </summary>
	/// <remarks>
	/// Set to <see langword="false"/> when embedding the input inside a container, such as a table or grid, that handles arrow-key focus navigation.
	/// </remarks>
	[Parameter]
	public bool UseArrowKeyNavigation { get; set; } = true;

	/// <summary>
	/// An optional function used to compute the popout's value when initialized or synced from the bound value.
	/// </summary>
	/// <remarks>
	/// Useful for scenarios such as rounding to the nearest 15-minute interval or setting a default time when the bound value is <see langword="null"/>.
	/// </remarks>
	[Parameter]
	public Func<TimeSpan, TimeSpan>? PopoutInitializer { get; set; }

	/// <summary>
	/// Gets or sets the associated <see cref="ElementReference"/>.
	/// <para>
	/// May be <see langword="null"/> if accessed before the component is rendered.
	/// </para>
	/// </summary>
	[DisallowNull]
	public ElementReference? Element { get; private set; }

	[Inject]
	private IServiceProvider ServiceProvider { get; init; } = default!;

	[Inject]
	private IJSRuntime JsRuntime { get; init; } = default!;

	private static readonly string[] Filter = ["class", "datetimepicker-class", "icon-class"];
	private static readonly string[] EventFilter = ["onclick", "onfocusin", "onfocusout", "onkeydown"];
	private static readonly string[] CombinedFilter = [.. Filter, .. EventFilter, "onchange", "onfocus"];

	private TimeSpan? InitialValue;
	private TimeSpan PopoutValue;

	private bool IsPopoutDisplayed;
	private TimeSpanPart? IsPopoutRefreshing;
	private const string PopoutFormId = "easy-blazor-bulma-inputduration-popout-form";

	private ElementReference? TimePickerElement;
	private bool? RegisteredUseArrowKeyNavigation;
	private readonly string[] DefaultKeys = ["ArrowDown", "ArrowUp"];

	private string[] PreventDefaultKeys => UseArrowKeyNavigation ? DefaultKeys : [];

	/// <summary>
	/// Indicates whether the main input is currently focused. Used to determine whether to apply formatting to the value.
	/// </summary>
	private bool IsFocused;

	/// <summary>
	/// Returns the largest time component currently displayed in the popout.
	/// </summary>
	private TimeSpanPart TopMostPart
	{
		get
		{
			if (Options.HasFlag(InputDurationOptions.ShowDays))
				return TimeSpanPart.Days;
			else if (Options.HasFlag(InputDurationOptions.ShowHours))
				return TimeSpanPart.Hours;
			else if (Options.HasFlag(InputDurationOptions.ShowMinutes))
				return TimeSpanPart.Minutes;
			else if (Options.HasFlag(InputDurationOptions.ShowSeconds))
				return TimeSpanPart.Seconds;
			else
				return TimeSpanPart.Milliseconds;
		}
	}

	private readonly Type UnderlyingType = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);
	private bool IsNullable;
	private bool IsInitialized;
	private ILogger<InputDuration<TValue>>? Logger;

	private CultureInfo DisplayProvider => Culture ?? CultureInfo.CurrentCulture;
	private CultureInfo FormatProvider => Culture ?? CultureInfo.InvariantCulture;

	private string MainCssClass
	{
		get
		{
			var css = "input";

			if (DisplayStatus.HasFlag(InputStatus.BackgroundDanger))
				css += " is-danger";
			else if (DisplayStatus.HasFlag(InputStatus.BackgroundWarning))
				css += " is-warning";
			else if (DisplayStatus.HasFlag(InputStatus.BackgroundSuccess))
				css += " is-success";

			return string.Join(' ', css, CssClass);
		}
	}

	private string TimePickerCssClass
	{
		get
		{
			var css = "datetimepicker";

			if (Options.HasFlag(InputDurationOptions.HoverPopout))
				css += " is-hoverable";

			if (IsPopoutDisplayed && AdditionalAttributes.IsDisabled() == false)
				css += " is-active";

			if (Options.HasFlag(InputDurationOptions.PopoutBottom))
				css += " datetimepicker-below";
			else if (Options.HasFlag(InputDurationOptions.PopoutTop))
				css += " datetimepicker-above";

			if (Options.HasFlag(InputDurationOptions.PopoutLeft))
				css += " datetimepicker-left";
			else if (Options.HasFlag(InputDurationOptions.PopoutRight))
				css += " datetimepicker-right";

			return string.Join(' ', css, AdditionalAttributes.GetValue("datetimepicker-class"));
		}
	}

	private string IconCssClass
	{
		get
		{
			var css = "material-icons icon is-left";

			if (MainCssClass.Contains("is-small"))
				css += " is-small";

			if (DisplayStatus.HasFlag(InputStatus.IconDanger))
				css += " has-text-danger";
			else if (DisplayStatus.HasFlag(InputStatus.IconWarning))
				css += " has-text-warning";
			else if (DisplayStatus.HasFlag(InputStatus.IconSuccess))
				css += " has-text-success";

			return string.Join(' ', css, AdditionalAttributes.GetValue("icon-class"));
		}
	}

	private TimeSpan ValueAsTimeSpan
	{
		get
		{
			if (IsNullable && CurrentValue == null)
				return TimeSpan.Zero;
			else if (UnderlyingType == typeof(TimeSpan))
				return (TimeSpan)Convert.ChangeType(CurrentValue!, typeof(TimeSpan));
			else
				return ((TimeOnly)(object)CurrentValue!).ToTimeSpan();
		}
	}

	/// <inheritdoc />
	protected override void OnInitialized()
	{
		// Type checks
		IsNullable = Nullable.GetUnderlyingType(typeof(TValue)) != null;

		if (UnderlyingType != typeof(TimeSpan) && UnderlyingType != typeof(TimeOnly))
			throw new InvalidOperationException($"Unsupported type param '{UnderlyingType.Name}'. Must be of type {nameof(TimeSpan)} or {nameof(TimeOnly)}.");

		// Get services
		Logger = ServiceProvider.GetService<ILogger<InputDuration<TValue>>>();
		Options = GetValidatedOptions(Options, true);

		// Set starting values
		InitialValue = IsNullable && CurrentValue == null ? null : ValueAsTimeSpan;
		PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsTimeSpan) : ValueAsTimeSpan;
		IsInitialized = true;
	}

	/// <inheritdoc />
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		await base.OnAfterRenderAsync(firstRender);

		if (TimePickerElement != null && TimePickerElement.Value.Id != null)
		{
			if (firstRender)
				await JsRuntime.RegisterWheelPreventDefault(TimePickerElement.Value, "input[type='number']");

			if (RegisteredUseArrowKeyNavigation != UseArrowKeyNavigation)
			{
				if (UseArrowKeyNavigation)
					await JsRuntime.RegisterKeyDownPreventDefault(TimePickerElement.Value, PreventDefaultKeys, targetSelector: "input[type='number']");
				else if (RegisteredUseArrowKeyNavigation == true)
					await JsRuntime.UnregisterKeyDownPreventDefault(TimePickerElement.Value);

				RegisteredUseArrowKeyNavigation = UseArrowKeyNavigation;
			}
		}
	}

	/// <inheritdoc />
	public async override Task SetParametersAsync(ParameterView parameters)
	{
		var changed = parameters.TryGetValue<TValue>(nameof(Value), out var updated) && EqualityComparer<TValue>.Default.Equals(updated, Value) == false;
		var log = IsInitialized && parameters.TryGetValue<InputDurationOptions>(nameof(Options), out var options) && GetValidatedOptions(options, false) != Options;

		await base.SetParametersAsync(parameters);

		if (IsInitialized)
		{
			var validated = GetValidatedOptions(Options, log);

			if (validated != Options)
				Options = validated;
		}

		if (changed)
			PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsTimeSpan) : ValueAsTimeSpan;
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (TimePickerElement != null && TimePickerElement.Value.Id != null)
		{
			try
			{
				await JsRuntime.UnregisterKeyDownPreventDefault(TimePickerElement.Value);
				await JsRuntime.UnregisterWheelPreventDefault(TimePickerElement.Value);
			}
			catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or ObjectDisposedException) { }
		}

		((IDisposable)this).Dispose();
		GC.SuppressFinalize(this);
	}

	private InputDurationOptions GetValidatedOptions(InputDurationOptions options, bool log)
	{
		// Configure logging
		var logger = log ? Logger : null;

		// Default options
		if (options == InputDurationOptions.None)
		{
			options = InputDurationOptions.ClickPopout | InputDurationOptions.PopoutBottom | InputDurationOptions.PopoutLeft | InputDurationOptions.ShowResetButton | InputDurationOptions.UpdateOnPopoutChange | InputDurationOptions.UseAutomaticStatusColors | InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds | InputDurationOptions.ValidateTextInput;
			logger?.LogWarning("No options were provided for InputDuration; applying default options.");
		}

		// Type checks
		if (UnderlyingType == typeof(TimeOnly) && options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.AllowNegative | InputDurationOptions.AllowGreaterThan24Hours | InputDurationOptions.DisplayDaysAsHours))
		{
			options &= ~(InputDurationOptions.ShowDays | InputDurationOptions.AllowNegative | InputDurationOptions.AllowGreaterThan24Hours | InputDurationOptions.DisplayDaysAsHours);
			logger?.LogWarning("Cannot set ShowDays, AllowNegative, AllowGreaterThan24Hours, or DisplayDaysAsHours flags when using {type} with InputDuration.", nameof(TimeOnly));
		}

		// Popout checks
		if (options.HasAnyFlag(InputDurationOptions.NoPopout | InputDurationOptions.HoverPopout | InputDurationOptions.ClickPopout) == false)
		{
			options |= InputDurationOptions.NoPopout;
			logger?.LogInformation("No popout trigger option set for InputDuration; defaulting to NoPopout.");
		}

		if (options.HasFlag(InputDurationOptions.NoPopout) && options.HasAnyFlag(InputDurationOptions.HoverPopout | InputDurationOptions.ClickPopout))
		{
			options &= ~(InputDurationOptions.HoverPopout | InputDurationOptions.ClickPopout);
			logger?.LogInformation("Cannot combine NoPopout with HoverPopout or ClickPopout for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.PopoutTop | InputDurationOptions.PopoutBottom))
		{
			options &= ~InputDurationOptions.PopoutTop;
			logger?.LogInformation("Cannot set both PopoutTop and PopoutBottom for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.PopoutLeft | InputDurationOptions.PopoutRight))
		{
			options &= ~InputDurationOptions.PopoutRight;
			logger?.LogInformation("Cannot set both PopoutLeft and PopoutRight for InputDuration.");
		}

		// Display X as Y checks
		if (options.HasAllFlags(InputDurationOptions.DisplayDaysAsHours | InputDurationOptions.ShowDays) || (options.HasFlag(InputDurationOptions.DisplayDaysAsHours) && options.HasFlag(InputDurationOptions.ShowHours) == false))
		{
			options &= ~InputDurationOptions.DisplayDaysAsHours;
			logger?.LogWarning("DisplayDaysAsHours requires ShowHours and cannot be combined with ShowDays for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.DisplayHoursAsMinutes | InputDurationOptions.ShowHours) || (options.HasFlag(InputDurationOptions.DisplayHoursAsMinutes) && (options.HasFlag(InputDurationOptions.ShowMinutes) == false || options.HasFlag(InputDurationOptions.ShowDays))))
		{
			options &= ~InputDurationOptions.DisplayHoursAsMinutes;
			logger?.LogWarning("DisplayHoursAsMinutes requires ShowMinutes and cannot be combined with ShowDays or ShowHours for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.DisplayMinutesAsSeconds | InputDurationOptions.ShowMinutes) || (options.HasFlag(InputDurationOptions.DisplayMinutesAsSeconds) && (options.HasFlag(InputDurationOptions.ShowSeconds) == false || options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowHours))))
		{
			options &= ~InputDurationOptions.DisplayMinutesAsSeconds;
			logger?.LogWarning("DisplayMinutesAsSeconds requires ShowSeconds and cannot be combined with ShowDays, ShowHours, or ShowMinutes for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.DisplayDaysAsHours | InputDurationOptions.DisplayHoursAsMinutes))
		{
			options &= ~InputDurationOptions.DisplayDaysAsHours;
			logger?.LogWarning("Cannot set both DisplayDaysAsHours and DisplayHoursAsMinutes for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.DisplayDaysAsHours | InputDurationOptions.DisplayMinutesAsSeconds))
		{
			options &= ~InputDurationOptions.DisplayDaysAsHours;
			logger?.LogWarning("Cannot set both DisplayDaysAsHours and DisplayMinutesAsSeconds for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.DisplayHoursAsMinutes | InputDurationOptions.DisplayMinutesAsSeconds))
		{
			options &= ~InputDurationOptions.DisplayHoursAsMinutes;
			logger?.LogWarning("Cannot set both DisplayHoursAsMinutes and DisplayMinutesAsSeconds for InputDuration.");
		}

		if (options.HasAllFlags(InputDurationOptions.DisplayMinutesAsSeconds | InputDurationOptions.ConvertDecimals))
		{
			options &= ~InputDurationOptions.ConvertDecimals;
			logger?.LogWarning("Cannot combine ConvertDecimals with DisplayMinutesAsSeconds for InputDuration.");
		}

		// Too many or missing parts checks
		if (options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds | InputDurationOptions.ShowMilliseconds) == false)
		{
			options |= InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds;
			logger?.LogWarning("Must set at least one unit display flag for InputDuration; defaulting to hours, minutes, and seconds.");
		}

		if (options.HasFlag(InputDurationOptions.ShowMilliseconds) && options.HasFlag(InputDurationOptions.ShowSeconds) == false && options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes))
		{
			options &= ~InputDurationOptions.ShowMilliseconds;
			logger?.LogWarning("Cannot combine ShowMilliseconds with days, hours, or minutes without ShowSeconds for InputDuration.");
		}

		if (options.HasFlag(InputDurationOptions.ShowDays) && options.HasFlag(InputDurationOptions.ShowHours) == false && options.HasAnyFlag(InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds))
		{
			options |= InputDurationOptions.ShowHours;
			logger?.LogWarning("Added ShowHours because InputDuration cannot skip hours between days and smaller units.");
		}

		if (options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowHours) && options.HasFlag(InputDurationOptions.ShowMinutes) == false && options.HasFlag(InputDurationOptions.ShowSeconds))
		{
			options |= InputDurationOptions.ShowMinutes;
			logger?.LogWarning("Added ShowMinutes because InputDuration cannot skip minutes between hours and seconds.");
		}

		if (options.HasFlag(InputDurationOptions.ShowDays) && options.HasFlag(InputDurationOptions.AllowGreaterThan24Hours) == false)
		{
			options |= InputDurationOptions.AllowGreaterThan24Hours;
			logger?.LogWarning("Added AllowGreaterThan24Hours because ShowDays is set for InputDuration.");
		}

		if (options.HasFlag(InputDurationOptions.ConvertDecimals) && (options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowMilliseconds) || BitOperations.PopCount((uint)(options & (InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds))) < 2))
		{
			options &= ~InputDurationOptions.ConvertDecimals;
			logger?.LogWarning("ConvertDecimals requires at least two of ShowHours, ShowMinutes, or ShowSeconds and cannot be combined with ShowDays or ShowMilliseconds for InputDuration.");
		}

		return options;
	}

	/// <inheritdoc/>
	protected override bool TryParseValueFromString(string? value, [MaybeNullWhen(false)] out TValue result, [NotNullWhen(false)] out string? validationErrorMessage)
	{
		// Validate
		if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
			ResetStatus();

		var valid = new[] { '0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '-', '.', ':' };

		if (string.IsNullOrWhiteSpace(value) == false && Options.HasFlag(InputDurationOptions.ValidateTextInput))
		{
			if (value.Any(x => valid.Contains(x) == false))
			{
				result = default;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The {0} field must contain only digits, '-', '.', and ':'.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}

			if (Options.HasFlag(InputDurationOptions.AllowNegative) == false && value.Contains('-'))
			{
				result = default;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The {0} field does not have the AllowNegative option enabled.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}

			var allowedPeriods = Options.HasAllFlags(InputDurationOptions.ShowDays | InputDurationOptions.ShowMilliseconds) &&
				Options.HasFlag(InputDurationOptions.DisplayDaysAsHours) == false ? 2 : 1;

			if (value.Count(x => x == '-') > 1 || value.Count(x => x == '.') > allowedPeriods || value.Count(x => x == ':') > 2)
			{
				result = default;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The {0} field contains too many separators.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}

			if (value.Contains('-') && value.StartsWith('-') == false)
			{
				result = default;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The negative sign may only appear at the start of the {0} field.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}

			if (Options.HasFlag(InputDurationOptions.DisplayMinutesAsSeconds) && Options.HasFlag(InputDurationOptions.ShowMilliseconds) == false && value.Contains('.'))
			{
				result = default;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "Cannot enter decimal values when DisplayMinutesAsSeconds is active in the {0} field.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}
		}

		// Fix formatting
		if (string.IsNullOrWhiteSpace(value) == false)
			value = FixStringFormatting(value);

		// Try parse
		try
		{
			if (string.IsNullOrWhiteSpace(value) == false && Options.HasFlag(InputDurationOptions.ConvertDecimals) && value.Count(x => x == '.') == 1)
			{
				var parts = value.Split('.');

				if (float.TryParse($"0.{parts[1]}", CultureInfo.InvariantCulture, out var parsed) && (parsed * 60.0) < 59.5)
					value = $"{parts[0]}:{((int)Math.Round(parsed * 60.0)).ToString(CultureInfo.InvariantCulture).PadLeft(2, '0')}";
				else
					throw new FormatException("Failed converting decimal to minutes or seconds.");
			}

			if (string.IsNullOrWhiteSpace(value))
			{
				result = default!;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundSuccess;

				validationErrorMessage = null;
				return true;
			}
			else if (BindConverter.TryConvertTo(value, FormatProvider, out result))
			{
				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundSuccess;

				validationErrorMessage = null;
				return true;
			}
			else
			{
				result = default;

				if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The {0} field must be a time.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}
		}
		catch (Exception e) when (e is FormatException || e is OverflowException)
		{
			result = default;

			if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
				DisplayStatus |= InputStatus.BackgroundDanger;

			validationErrorMessage = string.Format(DisplayProvider, "The {0} could not be parsed as a time. Example: 1.03:15:43 = 1 day, 3 hours, 15 minutes, 43 seconds", DisplayName ?? FieldIdentifier.FieldName);
			return false;
		}
	}

	private string FixStringFormatting(string value)
	{
		// Invalid start
		var negative = value.StartsWith('-');

		if (negative)
			value = value.TrimStart('-');

		if (value.StartsWith('.') || value.StartsWith(':'))
			value = $"0{value}";

		// Invalid end
		if (value.EndsWith('.') || value.EndsWith(':'))
			value = $"{value}00";

		var showOnlyMilliseconds = Options.HasFlag(InputDurationOptions.ShowMilliseconds) &&
			Options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds) == false;

		if (showOnlyMilliseconds)
		{
			var totalMilliseconds = Math.Abs(double.Parse(value, CultureInfo.InvariantCulture));
			value = TimeSpan.FromMilliseconds(totalMilliseconds).ToString("c", CultureInfo.InvariantCulture);

			return negative ? '-' + value : value;
		}

		// Decimal values
		if (value.Contains('.') && value.Contains(':') == false)
		{
			if (Options.HasFlag(InputDurationOptions.DisplayDaysAsHours))
			{
				var parts = value.Split('.');
				var partial = float.Parse($"0.{parts[1]}", CultureInfo.InvariantCulture) * 60.0;
				var end = partial < 59.5 ? ((int)Math.Round(partial)).ToString(CultureInfo.InvariantCulture).PadLeft(2, '0') : "59";

				value = $"{parts[0]}:{end}:00";
			}
			else if (Options.HasFlag(InputDurationOptions.DisplayHoursAsMinutes))
			{
				var parts = value.Split('.');
				var partial = float.Parse($"0.{parts[1]}", CultureInfo.InvariantCulture) * 60.0;
				var end = partial < 59.5 ? ((int)Math.Round(partial)).ToString(CultureInfo.InvariantCulture).PadLeft(2, '0') : "59";

				value = $"{parts[0]}:{end}";
			}
		}

		// Integral values
		if (value.Contains('.') == false && value.Contains(':') == false)
		{
			if (Options.HasFlag(InputDurationOptions.ShowDays))
				value = $"{value}.00:00:00";
			else if (Options.HasFlag(InputDurationOptions.ShowHours))
				value = $"{value}:00:00";
			else if (Options.HasFlag(InputDurationOptions.DisplayHoursAsMinutes))
				value = $"{value}:00";
			else if (Options.HasFlag(InputDurationOptions.ShowMinutes))
				value = $"00:{value}:00";
			else if (Options.HasFlag(InputDurationOptions.DisplayMinutesAsSeconds) == false && Options.HasFlag(InputDurationOptions.ShowSeconds))
				value = $"00:00:{value}";
		}

		// Custom display parsing
		if (Options.HasFlag(InputDurationOptions.DisplayDaysAsHours))
		{
			var parts = value.Split(':');
			var duration = TimeSpan.FromHours(Math.Abs(double.Parse(parts[0], CultureInfo.InvariantCulture)));

			if (parts.Length > 1)
				duration += TimeSpan.FromMinutes(double.Parse(parts[1], CultureInfo.InvariantCulture));

			if (parts.Length > 2)
				duration += TimeSpan.FromSeconds(double.Parse(parts[2], CultureInfo.InvariantCulture));

			value = duration.ToString("c", CultureInfo.InvariantCulture);
		}
		else if (Options.HasFlag(InputDurationOptions.DisplayHoursAsMinutes))
		{
			var parts = value.Split(':');
			var duration = TimeSpan.FromMinutes(Math.Abs(double.Parse(parts[0], CultureInfo.InvariantCulture)));

			if (parts.Length > 1)
				duration += TimeSpan.FromSeconds(double.Parse(parts[1], CultureInfo.InvariantCulture));

			value = duration.ToString("c", CultureInfo.InvariantCulture);
		}
		else if (Options.HasFlag(InputDurationOptions.DisplayMinutesAsSeconds))
		{
			var totalSeconds = Math.Abs(double.Parse(value, CultureInfo.InvariantCulture));
			value = TimeSpan.FromSeconds(totalSeconds).ToString("c", CultureInfo.InvariantCulture);
		}

		if (negative)
			return '-' + value;
		else
			return value;
	}

	/// <inheritdoc />
	protected override string FormatValueAsString(TValue? value)
	{
		if (IsFocused == false && Formatter != null)
			return Formatter(value) ?? string.Empty;
		else if (IsFocused == false && string.IsNullOrWhiteSpace(DisplayFormat) == false && value != null && value is IFormattable formattable)
			return formattable.ToString(DisplayFormat, DisplayProvider);
		else
			return value switch
			{
				TimeSpan timeSpanValue => FormatTimeSpan(timeSpanValue),
				TimeOnly timeOnlyValue => FormatTimeOnly(timeOnlyValue),
				_ => string.Empty
			};
	}

	private string FormatTimeSpan(TimeSpan value)
	{
		if (Options.HasFlag(InputDurationOptions.AllowNegative) == false && value < TimeSpan.Zero)
			value = TimeSpan.Zero;

		if (Options.HasFlag(InputDurationOptions.AllowGreaterThan24Hours) == false && value >= TimeSpan.FromDays(1))
			value = TimeSpan.FromDays(1).Add(Options.HasFlag(InputDurationOptions.ShowMilliseconds) ? TimeSpan.FromMilliseconds(-1) : TimeSpan.FromSeconds(-1));

		var formatted = "";
		var negative = value < TimeSpan.Zero;

		if (negative)
			formatted += '-';

		if (Options.HasFlag(InputDurationOptions.ShowDays))
			formatted += value.ToString("%d", FormatProvider) + '.';

		if (Options.HasFlag(InputDurationOptions.ShowHours))
		{
			if (Options.HasFlag(InputDurationOptions.ShowDays))
				formatted += value.ToString("hh", FormatProvider) + ':';
			else if (Options.HasFlag(InputDurationOptions.DisplayDaysAsHours))
				formatted += (negative ? Math.Abs((int)Math.Ceiling(value.TotalHours)) : (int)Math.Floor(value.TotalHours)).ToString(FormatProvider) + ':';
			else
				formatted += value.ToString("%h", FormatProvider) + ':';
		}

		if (Options.HasFlag(InputDurationOptions.ShowMinutes))
		{
			if (Options.HasFlag(InputDurationOptions.ShowHours))
				formatted += value.ToString("mm", FormatProvider) + ':';
			else if (Options.HasFlag(InputDurationOptions.DisplayHoursAsMinutes))
				formatted += (negative ? Math.Abs((int)Math.Ceiling(value.TotalMinutes)) : (int)Math.Floor(value.TotalMinutes)).ToString(FormatProvider) + ':';
			else
				formatted += value.ToString("%m", FormatProvider) + ':';
		}

		if (Options.HasFlag(InputDurationOptions.ShowSeconds))
		{
			if (Options.HasFlag(InputDurationOptions.ShowMinutes))
				formatted += value.ToString("ss", FormatProvider);
			else if (Options.HasFlag(InputDurationOptions.DisplayMinutesAsSeconds))
				formatted += (negative ? Math.Abs((int)Math.Ceiling(value.TotalSeconds)) : (int)Math.Floor(value.TotalSeconds)).ToString(FormatProvider);
			else
				formatted += value.ToString("%s", FormatProvider);
		}

		if (Options.HasFlag(InputDurationOptions.ShowMilliseconds))
		{
			if (Options.HasAnyFlag(InputDurationOptions.ShowDays | InputDurationOptions.ShowHours | InputDurationOptions.ShowMinutes | InputDurationOptions.ShowSeconds))
				formatted += '.';

			formatted += value.ToString("fff", FormatProvider);
		}

		return formatted.TrimEnd('.', ':');
	}

	private string FormatTimeOnly(TimeOnly value) => FormatTimeSpan(value.ToTimeSpan());

	private void CheckKeyPress(KeyboardEventArgs args)
	{
		if (args.Key == "Escape" || args.Key == "Tab")
			ClosePopout();
	}

	private void OpenPopout()
	{
		if (IsPopoutDisplayed || Options.HasFlag(InputDurationOptions.NoPopout))
			return;

		IsPopoutDisplayed = true;

		if (Options.HasFlag(InputDurationOptions.UseAutomaticStatusColors))
			ResetStatus();
	}

	private async Task OnMainInputClicked(MouseEventArgs args)
	{
		if (Options.HasFlag(InputDurationOptions.ClickPopout))
			OpenPopout();
	}

	/// <summary>
	/// Sets the <see cref="IsFocused"/> property to true and opens the popout if applicable.
	/// </summary>
	private async Task OnMainInputFocus(FocusEventArgs args)
	{
		IsFocused = true;

		if (Options.HasFlag(InputDurationOptions.ClickPopout))
			OpenPopout();

		await AdditionalAttributes.InvokeEventCallbackAsync("onfocus", args);
	}

	/// <summary>
	/// Sets the <see cref="IsFocused"/> property to false.
	/// </summary>
	private void OnMainInputFocusOut() => IsFocused = false;

	private void ClosePopout(bool save = false, bool reset = false)
	{
		if ((IsPopoutDisplayed == false && Options.HasFlag(InputDurationOptions.HoverPopout) == false) || Options.HasFlag(InputDurationOptions.NoPopout))
			return;

		IsPopoutDisplayed = false;

		if (reset && InitialValue != null)
			PopoutValue = InitialValue.Value;
		else if (reset)
			PopoutValue = TimeSpan.Zero;

		if (reset && IsNullable && InitialValue == null)
			CurrentValueAsString = null;
		else if (save || reset)
			CurrentValueAsString = FormatTimeSpan(PopoutValue);

		if (reset && PopoutInitializer != null)
			PopoutValue = PopoutInitializer.Invoke(PopoutValue);
	}

	private void ResetButtonHandler()
	{
		if (IsNullable && InitialValue == null)
			CurrentValueAsString = null;
		else
			CurrentValueAsString = FormatTimeSpan(InitialValue!.Value);

		PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsTimeSpan) : ValueAsTimeSpan;
	}

	private void OnChange(ChangeEventArgs args)
	{
		CurrentValueAsString = args.Value?.ToString();
		PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsTimeSpan) : ValueAsTimeSpan;
	}

	private void OnKeyDown(KeyboardEventArgs args, TimeSpanPart part)
	{
		if (UseArrowKeyNavigation == false || DefaultKeys.Contains(args.Key) == false)
			return;

		var adjustment = part switch
		{
			TimeSpanPart.Days => TimeSpan.FromDays(StepDays),
			TimeSpanPart.Hours => TimeSpan.FromHours(StepHours),
			TimeSpanPart.Minutes => TimeSpan.FromMinutes(StepMinutes),
			TimeSpanPart.Seconds => TimeSpan.FromSeconds(StepSeconds),
			TimeSpanPart.Milliseconds => TimeSpan.FromMilliseconds(StepMilliseconds),
			_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid TimeSpanPart value.")
		};

		if (args.Key == "ArrowUp")
			UpdatePopoutValue(adjustment);
		else if (args.Key == "ArrowDown")
			UpdatePopoutValue(adjustment.Negate());
	}

	private void OnWheel(WheelEventArgs args, TimeSpanPart part)
	{
		if (args.DeltaY == 0)
			return;

		var adjustment = part switch
		{
			TimeSpanPart.Days => TimeSpan.FromDays(StepDays),
			TimeSpanPart.Hours => TimeSpan.FromHours(StepHours),
			TimeSpanPart.Minutes => TimeSpan.FromMinutes(StepMinutes),
			TimeSpanPart.Seconds => TimeSpan.FromSeconds(StepSeconds),
			TimeSpanPart.Milliseconds => TimeSpan.FromMilliseconds(StepMilliseconds),
			_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid TimeSpanPart value.")
		};

		if (args.DeltaY < 0)
			UpdatePopoutValue(adjustment);
		else
			UpdatePopoutValue(adjustment.Negate());
	}

	private void UpdatePopoutValue(TimeSpan adjustment)
	{
		var adjusted = PopoutValue.Add(adjustment);

		if (Options.HasFlag(InputDurationOptions.AllowNegative) == false && adjusted < TimeSpan.Zero)
			PopoutValue = TimeSpan.Zero;
		else if (Options.HasFlag(InputDurationOptions.AllowGreaterThan24Hours) == false && adjusted >= TimeSpan.FromDays(1))
			PopoutValue = TimeSpan.FromDays(1).Add(Options.HasFlag(InputDurationOptions.ShowMilliseconds) ? TimeSpan.FromMilliseconds(-1) : TimeSpan.FromSeconds(-1));
		else
			PopoutValue = adjusted;

		if (Options.HasFlag(InputDurationOptions.UpdateOnPopoutChange))
			CurrentValueAsString = FormatTimeSpan(PopoutValue);
	}

	/// <summary>
	/// Updates the popout value based on the user input for days, hours, minutes, seconds, or milliseconds.
	/// </summary>
	/// <param name="args">The change event arguments containing the new value.</param>
	/// <param name="part">The part of the time being updated (days, hours, minutes, seconds, or milliseconds).</param>
	/// <remarks>
	/// Values within the natural range of the component replace the current value, any other value is added to it instead.
	/// Entries into <see cref="TopMostPart"/> are always absolute and signed, entries into any other component are applied in the direction of the current sign so that they adjust the magnitude of the value.
	/// </remarks>
	private async Task UpdatePopoutValue(ChangeEventArgs args, TimeSpanPart part)
	{
		if (long.TryParse(args.Value?.ToString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var updated) == false)
			return;

		var (ticks, maximum) = part switch
		{
			TimeSpanPart.Days => (TimeSpan.TicksPerDay, (int?)null),
			TimeSpanPart.Hours => (TimeSpan.TicksPerHour, 23),
			TimeSpanPart.Minutes => (TimeSpan.TicksPerMinute, 59),
			TimeSpanPart.Seconds => (TimeSpan.TicksPerSecond, 59),
			TimeSpanPart.Milliseconds => (TimeSpan.TicksPerMillisecond, 999),
			_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid TimeSpanPart value.")
		};

		var value = GetPopoutPart(part);
		var sign = (part == TopMostPart && updated < 0) || (part != TopMostPart && PopoutValue < TimeSpan.Zero) ? -1 : 1;

		if (part == TopMostPart)
			UpdatePopoutValue(TimeSpan.FromTicks((updated * ticks) + (sign * Math.Abs(PopoutValue.Ticks % ticks)) - PopoutValue.Ticks));
		else if (updated >= 0 && updated <= maximum)
			UpdatePopoutValue(TimeSpan.FromTicks(sign * (updated - value) * ticks));
		else
			UpdatePopoutValue(TimeSpan.FromTicks(sign * updated * ticks));

		if (GetPopoutPart(part) != value)
			return;

		IsPopoutRefreshing = part;

		try
		{
			await StateHasChangedAsync();
		}
		finally
		{
			IsPopoutRefreshing = null;
		}
	}

	/// <summary>
	/// Returns the value of the specified time component as displayed in the popout.
	/// </summary>
	/// <param name="part">The time component to read.</param>
	private long GetPopoutPart(TimeSpanPart part)
	{
		if (part == TopMostPart)
			return part switch
			{
				TimeSpanPart.Days => PopoutValue.Days,
				TimeSpanPart.Hours => (long)PopoutValue.TotalHours,
				TimeSpanPart.Minutes => (long)PopoutValue.TotalMinutes,
				TimeSpanPart.Seconds => (long)PopoutValue.TotalSeconds,
				TimeSpanPart.Milliseconds => (long)PopoutValue.TotalMilliseconds,
				_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid TimeSpanPart value.")
			};
		else
			return part switch
			{
				TimeSpanPart.Days => Math.Abs(PopoutValue.Days),
				TimeSpanPart.Hours => Math.Abs(PopoutValue.Hours),
				TimeSpanPart.Minutes => Math.Abs(PopoutValue.Minutes),
				TimeSpanPart.Seconds => Math.Abs(PopoutValue.Seconds),
				TimeSpanPart.Milliseconds => Math.Abs(PopoutValue.Milliseconds),
				_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid TimeSpanPart value.")
			};
	}

	private void ResetStatus()
	{
		DisplayStatus &= ~InputStatus.BackgroundDanger;
		DisplayStatus &= ~InputStatus.BackgroundWarning;
		DisplayStatus &= ~InputStatus.BackgroundSuccess;
	}

	private enum TimeSpanPart
	{
		Days,
		Hours,
		Minutes,
		Seconds,
		Milliseconds
	}
}
