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
/// An input component for editing date and time values. Supported types are <see cref="DateTime"/>, <see cref="DateOnly"/>, <see cref="TimeSpan"/>, and <see cref="TimeOnly"/>.
/// </summary>
/// <typeparam name="TValue"></typeparam>
/// <remarks>
/// There are 2 additional attributes that can be used: datetimepicker-class and icon-class. Each of which apply CSS classes to the resulting elements as per their names.
/// </remarks>
public partial class InputDateTime<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TValue> : EasyInputBase<TValue>, IAsyncDisposable
{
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
	/// Specifies the first day to display on the calendar view.
	/// </summary>
	[Parameter]
	public DayOfWeek StartOfWeek { get; set; } = DayOfWeek.Sunday;

	/// <summary>
	/// Specifies the number of years above and below the current year to display in the popout.
	/// </summary>
	[Parameter]
	public int PopoutYearRange { get; set; } = 12;

	/// <summary>
	/// An icon to display within the input.
	/// </summary>
	[Parameter]
	public string? Icon { get; set; } = "calendar_month";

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
	/// An optional formatter for the unfocused main textbox. Takes precedence over <see cref="DisplayFormat"/>.
	/// </summary>
	[Parameter]
	public Func<TValue?, string?>? Formatter { get; set; }

	/// <summary>
	/// The culture used with <see cref="DisplayFormat"/>. Defaults to <see cref="CultureInfo.InvariantCulture"/>.
	/// </summary>
	[Parameter]
	public CultureInfo? Culture { get; set; }

	/// <summary>
	/// The configuration options to apply to the component.
	/// </summary>
	[Parameter]
	public InputDateTimeOptions Options { get; set; } =
		InputDateTimeOptions.ClickPopout |
		InputDateTimeOptions.PopoutBottom |
		InputDateTimeOptions.PopoutLeft |
		InputDateTimeOptions.ShowNowButton |
		InputDateTimeOptions.ShowResetButton |
		InputDateTimeOptions.UpdateOnPopoutChange |
		InputDateTimeOptions.UseAutomaticStatusColors |
		InputDateTimeOptions.ShowDate |
		InputDateTimeOptions.ShowHours |
		InputDateTimeOptions.ShowMinutes |
		InputDateTimeOptions.CloseOnDateClicked |
		InputDateTimeOptions.ValidateTextInput;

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
	public Func<DateTime, DateTime>? PopoutInitializer { get; set; }

	/// <summary>
	/// Gets or sets the associated <see cref="ElementReference"/>.
	/// <para>
	/// May be <see langword="null"/> if accessed before the component is rendered.
	/// </para>
	/// </summary>
	[DisallowNull]
	public ElementReference? Element { get; private set; }

	private static readonly string[] Filter = ["class", "datetimepicker-class", "icon-class"];
	private static readonly string[] EventFilter = ["onclick", "onfocusin", "onfocusout", "onkeydown"];
	private static readonly string[] CombinedFilter = [.. Filter, .. EventFilter, "onchange", "onfocus"];

	[Inject]
	private IServiceProvider ServiceProvider { get; init; } = default!;

	[Inject]
	private IJSRuntime JsRuntime { get; init; } = default!;

	private DateTime? InitialValue;
	private DateTime PopoutValue;

	private bool IsPopoutDisplayed;
	private DateTimePart? IsPopoutRefreshing;
	private PopoutDisplayMode DisplayMode = PopoutDisplayMode.Calendar;
	private const string PopoutFormId = "easy-blazor-bulma-inputdatetime-popout-form";

	private ElementReference? TimePickerElement;
	private bool? RegisteredUseArrowKeyNavigation;
	private readonly string[] DefaultKeys = ["ArrowDown", "ArrowUp"];

	private string[] PreventDefaultKeys => UseArrowKeyNavigation ? DefaultKeys : [];

	/// <summary>
	/// Indicates whether the main input is currently focused. Used to determine whether to apply formatting to the value.
	/// </summary>
	private bool IsFocused;

	private readonly Type UnderlyingType = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);
	private bool IsNullable;
	private bool IsInitialized;
	private ILogger<InputDateTime<TValue>>? Logger;

	private CultureInfo DisplayProvider => Culture ?? CultureInfo.CurrentCulture;
	private CultureInfo FormatProvider => Culture ?? CultureInfo.InvariantCulture;
	private string DecimalSeparator => FormatProvider.NumberFormat.NumberDecimalSeparator;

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

			if (Options.HasFlag(InputDateTimeOptions.HoverPopout))
				css += " is-hoverable";

			if (IsPopoutDisplayed && AdditionalAttributes.IsDisabled() == false)
				css += " is-active";

			if (Options.HasFlag(InputDateTimeOptions.PopoutBottom))
				css += " datetimepicker-below";
			else if (Options.HasFlag(InputDateTimeOptions.PopoutTop))
				css += " datetimepicker-above";

			if (Options.HasFlag(InputDateTimeOptions.PopoutLeft))
				css += " datetimepicker-left";
			else if (Options.HasFlag(InputDateTimeOptions.PopoutRight))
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

	private DateTime ValueAsDateTime
	{
		get
		{
			if (IsNullable && CurrentValue == null)
				return DateTime.Now;
			else if (UnderlyingType == typeof(DateTime))
				return (DateTime)Convert.ChangeType(CurrentValue!, typeof(DateTime));
			else if (UnderlyingType == typeof(DateOnly))
				return ((DateOnly)(object)CurrentValue!).ToDateTime(TimeOnly.MinValue);
			else if (UnderlyingType == typeof(TimeSpan))
				return DateTime.Today.Add((TimeSpan)(object)CurrentValue!);
			else
				return DateOnly.FromDateTime(DateTime.Today).ToDateTime((TimeOnly)(object)CurrentValue!);
		}
	}

	/// <inheritdoc />
	protected override void OnInitialized()
	{
		// Type checks
		IsNullable = Nullable.GetUnderlyingType(typeof(TValue)) != null;

		if (UnderlyingType != typeof(DateTime) && UnderlyingType != typeof(DateOnly) && UnderlyingType != typeof(TimeSpan) && UnderlyingType != typeof(TimeOnly))
			throw new InvalidOperationException($"Unsupported type param '{UnderlyingType.Name}'. Must be of type {nameof(DateTime)}, {nameof(DateOnly)}, {nameof(TimeSpan)}, or {nameof(TimeOnly)}.");

		// Get services
		Logger = ServiceProvider.GetService<ILogger<InputDateTime<TValue>>>();
		Options = GetValidatedOptions(Options, true);

		// Set starting values
		InitialValue = IsNullable && CurrentValue == null ? null : ValueAsDateTime;
		PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsDateTime) : ValueAsDateTime;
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
		var log = IsInitialized && parameters.TryGetValue<InputDateTimeOptions>(nameof(Options), out var options) && GetValidatedOptions(options, false) != Options;

		await base.SetParametersAsync(parameters);

		if (IsInitialized)
		{
			var validated = GetValidatedOptions(Options, log);

			if (validated != Options)
				Options = validated;
		}

		if (changed)
			PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsDateTime) : ValueAsDateTime;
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

	private InputDateTimeOptions GetValidatedOptions(InputDateTimeOptions options, bool log)
	{
		// Configure logging
		var logger = log ? Logger : null;

		// Default options
		if (options == InputDateTimeOptions.None)
		{
			options = InputDateTimeOptions.ClickPopout | InputDateTimeOptions.PopoutBottom | InputDateTimeOptions.PopoutLeft | InputDateTimeOptions.ShowNowButton | InputDateTimeOptions.ShowResetButton | InputDateTimeOptions.UpdateOnPopoutChange | InputDateTimeOptions.UseAutomaticStatusColors | InputDateTimeOptions.ShowDate | InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.CloseOnDateClicked | InputDateTimeOptions.ValidateTextInput;
			logger?.LogWarning("No options were provided for InputDateTime; applying default options.");
		}

		// Type checks
		if ((UnderlyingType == typeof(TimeSpan) || UnderlyingType == typeof(TimeOnly)) && options.HasAnyFlag(InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds) == false)
		{
			options |= InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds;
			logger?.LogWarning("Must set at least one of ShowHours, ShowMinutes, or ShowSeconds flags when using {type} for InputDateTime to work correctly.", UnderlyingType.Name);
		}

		if (UnderlyingType == typeof(DateOnly) && options.HasFlag(InputDateTimeOptions.ShowDate) == false)
		{
			options |= InputDateTimeOptions.ShowDate;
			logger?.LogWarning("Must set ShowDate flag when using {type} for InputDateTime to work correctly.", nameof(DateOnly));
		}

		if (UnderlyingType == typeof(DateOnly) && options.HasAnyFlag(InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds))
		{
			options &= ~(InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds);
			logger?.LogWarning("Cannot set ShowHours, ShowMinutes, or ShowSeconds flags when using {type} with InputDateTime.", nameof(DateOnly));
		}

		if ((UnderlyingType == typeof(TimeSpan) || UnderlyingType == typeof(TimeOnly)) && options.HasFlag(InputDateTimeOptions.ShowDate))
		{
			options &= ~InputDateTimeOptions.ShowDate;
			logger?.LogWarning("Cannot set ShowDate flag when using {type} with InputDateTime.", UnderlyingType.Name);
		}

		if (UnderlyingType == typeof(DateTime) && options.HasAnyFlag(InputDateTimeOptions.ShowDate | InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds) == false)
		{
			options |= InputDateTimeOptions.ShowDate | InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes;
			logger?.LogWarning("Must set at least one of ShowDate, ShowHours, ShowMinutes, or ShowSeconds flags when using {type} for InputDateTime to work correctly.", nameof(DateTime));
		}

		// Popout checks
		if (options.HasAnyFlag(InputDateTimeOptions.NoPopout | InputDateTimeOptions.HoverPopout | InputDateTimeOptions.ClickPopout) == false)
		{
			options |= InputDateTimeOptions.NoPopout;
			logger?.LogInformation("No popout trigger option set for InputDateTime; defaulting to NoPopout.");
		}

		if (options.HasFlag(InputDateTimeOptions.NoPopout) && options.HasAnyFlag(InputDateTimeOptions.HoverPopout | InputDateTimeOptions.ClickPopout))
		{
			options &= ~(InputDateTimeOptions.HoverPopout | InputDateTimeOptions.ClickPopout);
			logger?.LogInformation("Cannot combine NoPopout with HoverPopout or ClickPopout for InputDateTime.");
		}

		if (options.HasAllFlags(InputDateTimeOptions.PopoutTop | InputDateTimeOptions.PopoutBottom))
		{
			options &= ~InputDateTimeOptions.PopoutTop;
			logger?.LogInformation("Cannot set both PopoutTop and PopoutBottom for InputDateTime.");
		}

		if (options.HasAllFlags(InputDateTimeOptions.PopoutLeft | InputDateTimeOptions.PopoutRight))
		{
			options &= ~InputDateTimeOptions.PopoutRight;
			logger?.LogInformation("Cannot set both PopoutLeft and PopoutRight for InputDateTime.");
		}

		// Missing parts checks
		if (options.HasAnyFlag(InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds) && options.HasFlag(InputDateTimeOptions.ShowHours) == false)
		{
			options |= InputDateTimeOptions.ShowHours;
			logger?.LogWarning("Added ShowHours because InputDateTime requires hours when minutes or seconds are displayed.");
		}

		if (options.HasFlag(InputDateTimeOptions.ShowHours) && options.HasFlag(InputDateTimeOptions.ShowMinutes) == false && options.HasFlag(InputDateTimeOptions.ShowSeconds))
		{
			options |= InputDateTimeOptions.ShowMinutes;
			logger?.LogWarning("Added ShowMinutes because InputDateTime cannot skip minutes between hours and seconds.");
		}

		if (options.HasFlag(InputDateTimeOptions.ConvertDecimals) && (options.HasFlag(InputDateTimeOptions.ShowDate) || BitOperations.PopCount((uint)(options & (InputDateTimeOptions.ShowHours | InputDateTimeOptions.ShowMinutes | InputDateTimeOptions.ShowSeconds))) < 2))
		{
			options &= ~InputDateTimeOptions.ConvertDecimals;
			logger?.LogWarning("ConvertDecimals requires at least two of ShowHours, ShowMinutes, or ShowSeconds and cannot be combined with ShowDate for InputDateTime.");
		}

		return options;
	}

	/// <inheritdoc />
	protected override bool TryParseValueFromString(string? value, [MaybeNullWhen(false)] out TValue result, [NotNullWhen(false)] out string? validationErrorMessage)
	{
		// Validate
		if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
			ResetStatus();

		if (string.IsNullOrWhiteSpace(value) == false && Options.HasFlag(InputDateTimeOptions.ValidateTextInput))
		{
			if (value.Count(x => x == '-') > 2 || value.Count(x => x == '/') > 2 || value.Count(x => x == ':') > 2)
			{
				result = default;

				if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The '-', '/' and ':' characters may only appear twice in the {0} field.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}
		}

		// Try parse
		try
		{
			if (string.IsNullOrWhiteSpace(value) == false)
				value = FixStringFormatting(value);

			if (string.IsNullOrWhiteSpace(value))
			{
				result = default!;

				if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundSuccess;

				validationErrorMessage = null;
				return true;
			}
			else if (BindConverter.TryConvertTo(value, FormatProvider, out result))
			{
				if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundSuccess;

				validationErrorMessage = null;
				return true;
			}
			else
			{
				result = default;

				if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
					DisplayStatus |= InputStatus.BackgroundDanger;

				validationErrorMessage = string.Format(DisplayProvider, "The {0} field must be a date or time.", DisplayName ?? FieldIdentifier.FieldName);
				return false;
			}
		}
		catch (Exception e) when (e is FormatException || e is OverflowException)
		{
			result = default;

			if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
				DisplayStatus |= InputStatus.BackgroundDanger;

			validationErrorMessage = string.Format(DisplayProvider, "The {0} could not be parsed as a date or time. Example: 2024-02-08 03:15:43", DisplayName ?? FieldIdentifier.FieldName);
			return false;
		}
	}

	private string FixStringFormatting(string value)
	{
		// Invalid start
		if (value.StartsWith(':') || (Options.HasFlag(InputDateTimeOptions.ShowDate) == false && value.StartsWith(DecimalSeparator)))
			value = $"0{value}";

		// Invalid end
		if (value.EndsWith(':') || (Options.HasFlag(InputDateTimeOptions.ShowDate) == false && value.EndsWith(DecimalSeparator)))
			value = $"{value}00";

		// Decimal values
		if (Options.HasFlag(InputDateTimeOptions.ConvertDecimals) && value.Split(DecimalSeparator).Length - 1 == 1)
		{
			var parts = value.Split(DecimalSeparator);

			if (float.TryParse($"0.{parts[1]}", CultureInfo.InvariantCulture, out var partial) == false)
				throw new FormatException("Failed converting decimal to minutes or seconds.");

			var end = (partial * 60.0F) < 59.5F ? ((int)Math.Round(partial * 60.0F)).ToString(CultureInfo.InvariantCulture).PadLeft(2, '0') : "59";

			value = $"{parts[0]}:{end}";
		}

		// Integral values
		if (Options.HasFlag(InputDateTimeOptions.ShowDate) == false && value.All(char.IsDigit))
			value = $"{value}:00:00";

		// Custom display parsing
		if (Options.HasAllFlags(InputDateTimeOptions.ShowDate | InputDateTimeOptions.ShowHours) && Options.HasFlag(InputDateTimeOptions.ShowMinutes) == false)
		{
			var parts = value.Split(' ');

			if (parts.Length > 1 && parts[1].Length is > 0 and <= 2 && parts[1].All(char.IsDigit))
				value = $"{value}:00";
		}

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
				DateTime dateTimeValue => FormatDateTime(dateTimeValue),
				DateOnly dateOnlyValue => FormatDateOnly(dateOnlyValue),
				TimeSpan timeSpanValue => FormatTimeSpan(timeSpanValue),
				TimeOnly timeOnlyValue => FormatTimeOnly(timeOnlyValue),
				_ => string.Empty
			};
	}

	private string FormatDateTime(DateTime value)
	{
		var formatted = "";

		if (Options.HasFlag(InputDateTimeOptions.ShowDate))
			formatted += value.ToString("d", FormatProvider) + ' ';

		formatted += (Options.HasFlag(InputDateTimeOptions.ShowHours), Options.HasFlag(InputDateTimeOptions.ShowMinutes), Options.HasFlag(InputDateTimeOptions.ShowSeconds)) switch
		{
			(true, true, true) => value.ToString("T", FormatProvider),
			(true, true, _) => value.ToString("t", FormatProvider),
			(true, _, _) => value.ToString("HH", FormatProvider),
			_ => ""
		};

		return formatted.TrimEnd(' ');
	}

	private string FormatDateOnly(DateOnly value) => FormatDateTime(value.ToDateTime());

	private string FormatTimeSpan(TimeSpan value) => FormatDateTime(DateTime.Today.Add(value));

	private string FormatTimeOnly(TimeOnly value) => FormatTimeSpan(value.ToTimeSpan());

	private string? GetFullDisplayValue()
	{
		if (Options.HasFlag(InputDateTimeOptions.ShowFullValueBelow) == false || Value == null)
			return null;
		else if (UnderlyingType == typeof(DateTime))
			return ((DateTime)Convert.ChangeType(CurrentValue!, typeof(DateTime))).ToString("F", DisplayProvider);
		else if (UnderlyingType == typeof(DateOnly))
			return ((DateOnly)Convert.ChangeType(CurrentValue!, typeof(DateOnly))).ToString("D", DisplayProvider);
		else if (UnderlyingType == typeof(TimeSpan))
			return ((TimeSpan)Convert.ChangeType(CurrentValue!, typeof(TimeSpan))).ToString("G", DisplayProvider);
		else
			return DateTime.Today.Add(((TimeOnly)Convert.ChangeType(CurrentValue!, typeof(TimeOnly))).ToTimeSpan()).ToString("T", DisplayProvider);
	}

	private void CheckKeyPress(KeyboardEventArgs args)
	{
		if (args.Key == "Escape" || args.Key == "Tab")
			ClosePopout();
	}

	private void OpenPopout()
	{
		if (IsPopoutDisplayed || Options.HasFlag(InputDateTimeOptions.NoPopout))
			return;

		IsPopoutDisplayed = true;

		if (Options.HasFlag(InputDateTimeOptions.UseAutomaticStatusColors))
			ResetStatus();
	}

	private async Task OnMainInputClicked(MouseEventArgs args)
	{
		if (Options.HasFlag(InputDateTimeOptions.ClickPopout))
			OpenPopout();
	}

	private async Task OnMainInputFocus(FocusEventArgs args)
	{
		IsFocused = true;

		if (Options.HasFlag(InputDateTimeOptions.ClickPopout))
			OpenPopout();

		await AdditionalAttributes.InvokeEventCallbackAsync("onfocus", args);
	}

	private void OnMainInputFocusOut() => IsFocused = false;

	private void ClosePopout(bool save = false, bool reset = false, DateTime? value = null)
	{
		if ((IsPopoutDisplayed == false && Options.HasFlag(InputDateTimeOptions.HoverPopout) == false) || Options.HasFlag(InputDateTimeOptions.NoPopout))
			return;

		UpdateDisplayMode(PopoutDisplayMode.Calendar);
		IsPopoutDisplayed = false;

		if (value != null)
			PopoutValue = value.Value;
		else if (reset && InitialValue != null)
			PopoutValue = InitialValue.Value;
		else if (reset)
			PopoutValue = DateTime.Now;

		if (reset && IsNullable && InitialValue == null)
			CurrentValueAsString = null;
		else if (save || reset)
			CurrentValueAsString = FormatDateTime(PopoutValue);

		if ((value != null || reset) && PopoutInitializer != null)
			PopoutValue = PopoutInitializer.Invoke(PopoutValue);
	}

	private void ResetButtonHandler()
	{
		if (IsNullable && InitialValue == null)
			CurrentValueAsString = null;
		else
			CurrentValueAsString = FormatDateTime(InitialValue!.Value);

		PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsDateTime) : ValueAsDateTime;
	}

	private void OnChange(ChangeEventArgs args)
	{
		CurrentValueAsString = args.Value?.ToString();
		PopoutValue = PopoutInitializer != null ? PopoutInitializer.Invoke(ValueAsDateTime) : ValueAsDateTime;
	}

	private void OnYearSelected(int year)
	{
		UpdateDisplayMode(PopoutDisplayMode.Calendar);
		UpdatePopoutValue(year, PopoutValue.Month, PopoutValue.Day);
	}

	private void OnMonthSelected(int month)
	{
		UpdateDisplayMode(PopoutDisplayMode.Calendar);
		UpdatePopoutValue(PopoutValue.Year, month, PopoutValue.Day);
	}

	private void UpdateDisplayMode(PopoutDisplayMode displayMode)
	{
		if (Options.HasFlag(InputDateTimeOptions.ClickPopout))
			IsPopoutDisplayed = true;

		DisplayMode = displayMode;
	}

	private void OnKeyDown(KeyboardEventArgs args, DateTimePart part)
	{
		if (UseArrowKeyNavigation == false || DefaultKeys.Contains(args.Key) == false)
			return;

		var adjustment = part switch
		{
			DateTimePart.Hours => TimeSpan.FromHours(StepHours),
			DateTimePart.Minutes => TimeSpan.FromMinutes(StepMinutes),
			DateTimePart.Seconds => TimeSpan.FromSeconds(StepSeconds),
			_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid DateTimePart value.")
		};

		if (args.Key == "ArrowUp")
			UpdatePopoutValue(adjustment);
		else if (args.Key == "ArrowDown")
			UpdatePopoutValue(adjustment.Negate());
	}

	private void OnWheel(WheelEventArgs args, DateTimePart part)
	{
		if (args.DeltaY == 0)
			return;

		var adjustment = part switch
		{
			DateTimePart.Hours => TimeSpan.FromHours(StepHours),
			DateTimePart.Minutes => TimeSpan.FromMinutes(StepMinutes),
			DateTimePart.Seconds => TimeSpan.FromSeconds(StepSeconds),
			_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid DateTimePart value.")
		};

		if (args.DeltaY < 0)
			UpdatePopoutValue(adjustment);
		else
			UpdatePopoutValue(adjustment.Negate());
	}

	private void UpdatePopoutValue(TimeSpan adjustment)
	{
		PopoutValue = PopoutValue.Add(adjustment);

		if (Options.HasFlag(InputDateTimeOptions.UpdateOnPopoutChange))
		{
			if (UnderlyingType == typeof(DateTime))
				CurrentValueAsString = FormatDateTime(PopoutValue);
			else if (UnderlyingType == typeof(DateOnly))
				CurrentValueAsString = FormatDateOnly(DateOnly.FromDateTime(PopoutValue));
			else if (UnderlyingType == typeof(TimeSpan))
				CurrentValueAsString = FormatTimeSpan(PopoutValue.TimeOfDay);
			else
				CurrentValueAsString = FormatTimeOnly(TimeOnly.FromTimeSpan(PopoutValue.TimeOfDay));
		}
	}

	/// <summary>
	/// Updates the popout value based on the user input for hours, minutes, or seconds.
	/// </summary>
	/// <param name="args">The change event arguments containing the new value.</param>
	/// <param name="part">The part of the time being updated (hours, minutes, or seconds).</param>
	private async Task UpdatePopoutValue(ChangeEventArgs args, DateTimePart part)
	{
		if (long.TryParse(args.Value?.ToString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var updated) == false)
			return;

		var (ticks, value, maximum) = part switch
		{
			DateTimePart.Hours => (TimeSpan.TicksPerHour, PopoutValue.Hour, 23),
			DateTimePart.Minutes => (TimeSpan.TicksPerMinute, PopoutValue.Minute, 59),
			DateTimePart.Seconds => (TimeSpan.TicksPerSecond, PopoutValue.Second, 59),
			_ => throw new ArgumentOutOfRangeException(nameof(part), part, "Invalid DateTimePart value.")
		};

		if (updated >= 0 && updated <= maximum)
			UpdatePopoutValue(TimeSpan.FromTicks((updated - value) * ticks));
		else
			UpdatePopoutValue(TimeSpan.FromTicks(updated * ticks));

		if (
			(part == DateTimePart.Hours && PopoutValue.Hour != value) ||
			(part == DateTimePart.Minutes && PopoutValue.Minute != value) ||
			(part == DateTimePart.Seconds && PopoutValue.Second != value)
		) return;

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

	private void UpdatePopoutValue(int year, int month, int day)
	{
		if (day <= DateTime.DaysInMonth(year, month))
			PopoutValue = new DateTime(year, month, day).Add(PopoutValue.TimeOfDay);
		else
			PopoutValue = new DateTime(year, month, DateTime.DaysInMonth(year, month)).Add(PopoutValue.TimeOfDay);

		if (Options.HasFlag(InputDateTimeOptions.UpdateOnPopoutChange))
		{
			if (UnderlyingType == typeof(DateTime))
				CurrentValueAsString = FormatDateTime(PopoutValue);
			else if (UnderlyingType == typeof(DateOnly))
				CurrentValueAsString = FormatDateOnly(DateOnly.FromDateTime(PopoutValue));
			else if (UnderlyingType == typeof(TimeSpan))
				CurrentValueAsString = FormatTimeSpan(PopoutValue.TimeOfDay);
			else
				CurrentValueAsString = FormatTimeOnly(TimeOnly.FromTimeSpan(PopoutValue.TimeOfDay));
		}
	}

	private void UpdatePopoutValue(bool incrementMonth)
	{
		if (incrementMonth)
			PopoutValue = PopoutValue.AddMonths(1);
		else
			PopoutValue = PopoutValue.AddMonths(-1);

		if (Options.HasFlag(InputDateTimeOptions.UpdateOnPopoutChange))
		{
			if (UnderlyingType == typeof(DateTime))
				CurrentValueAsString = FormatDateTime(PopoutValue);
			else if (UnderlyingType == typeof(DateOnly))
				CurrentValueAsString = FormatDateOnly(DateOnly.FromDateTime(PopoutValue));
			else if (UnderlyingType == typeof(TimeSpan))
				CurrentValueAsString = FormatTimeSpan(PopoutValue.TimeOfDay);
			else
				CurrentValueAsString = FormatTimeOnly(TimeOnly.FromTimeSpan(PopoutValue.TimeOfDay));
		}
	}

	private void ResetStatus()
	{
		DisplayStatus &= ~InputStatus.BackgroundDanger;
		DisplayStatus &= ~InputStatus.BackgroundWarning;
		DisplayStatus &= ~InputStatus.BackgroundSuccess;
	}

	private IEnumerable<DateTime> GetCalendarDates()
	{
		DateTime first;

		if (PopoutValue >= DateTime.MinValue.AddYears(1) && PopoutValue <= DateTime.MaxValue.AddYears(-1))
			first = new DateTime(PopoutValue.Year, PopoutValue.Month, 1).AddDays(-1);
		else if (PopoutValue >= DateTime.MinValue.AddYears(1))
			first = DateTime.MaxValue.AddYears(-1);
		else
			first = DateTime.MinValue.AddYears(1);

		if (first.DayOfWeek != StartOfWeek)
			first = first.GetPreviousWeekday(StartOfWeek);

		for (var day = first.Date; day.Date <= first.AddDays(41); day = day.AddDays(1))
			yield return day;
	}

	private IEnumerable<DateTime> GetCalendarMonths()
	{
		var first = new DateTime(DateTime.Today.Year, 1, 1);

		for (var day = first.Date; day.Date < first.AddYears(1); day = day.AddMonths(1))
			yield return day;
	}

	private enum PopoutDisplayMode
	{
		Calendar,
		Months,
		Years
	}

	private enum DateTimePart
	{
		Hours,
		Minutes,
		Seconds
	}
}
