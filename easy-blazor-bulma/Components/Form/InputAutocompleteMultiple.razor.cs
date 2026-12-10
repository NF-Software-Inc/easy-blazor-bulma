using easy_core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using System.Diagnostics.CodeAnalysis;

namespace easy_blazor_bulma;

/// <summary>
/// An autocomplete input component for selecting multiple items from a list of suggestions. Selected items are shown as removable tags.
/// </summary>
///
/// <remarks>
/// <para>
/// Works like <see cref="InputAutocomplete{TItem, TValue}"/>, including keyboard navigation and the additional styling attributes. Only the differences are listed here.
/// </para>
/// <list type="bullet">
///   <item><term>Bound value</term><description>Binds to a <c>List&lt;TValue&gt;</c>. The list is modified in place when items are added or removed.</description></item>
///   <item><term>Selecting</term><description>Selecting a suggestion (click, Enter, or Tab with <see cref="InputAutocompleteOptions.AutoSelectOnExit"/>) adds it to the list and clears the text input. A suggestion that is already selected is not added again unless <see cref="InputAutocompleteOptions.AllowSameItem"/> is set.</description></item>
///   <item><term>Selected values</term><description>Each selected item is shown as its own tag with a remove button. The button is hidden when the input is disabled. Selected items are also marked in the suggestion list.</description></item>
///   <item><term><c>tag-class</c></term><description>Applies to every selected tag. Defaults to <c>is-success</c> unless another Bulma color class is given.</description></item>
/// </list>
/// </remarks>
///
/// <typeparam name="TItem">The type of suggestion displayed and searched.</typeparam>
/// <typeparam name="TValue">The type of each value in the bound list.</typeparam>
public partial class InputAutocompleteMultiple<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TItem, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] TValue> : InputBase<List<TValue>>, IAsyncDisposable
{
	/// <summary>
	/// The collection of items to search when typing in the input.
	/// </summary>
	[Parameter]
	[EditorRequired]
	public required IEnumerable<TItem> Items { get; set; }

	/// <summary>
	/// Limits the number of items displayed in the drop-down list when set.
	/// </summary>
	[Parameter]
	public int? DisplayCount { get; set; }

	/// <summary>
	/// A function to return the values to display in the drop-down list.
	/// </summary>
	[Parameter]
	[EditorRequired]
	public required Func<TItem, string> DisplayValue { get; set; }

	/// <summary>
	/// Projects a suggestion from <see cref="Items"/> to the value stored in the bound selection list.
	/// </summary>
	/// <remarks>
	/// When omitted, <typeparamref name="TItem"/> must be assignable to <typeparamref name="TValue"/>, ignoring nullability.
	/// This allows identity binding as well as binding an item type to a base class or interface it implements.
	/// </remarks>
	[Parameter]
	public Func<TItem, TValue>? ValueSelector { get; set; }

	/// <summary>
	/// A function to filter the display items.
	/// </summary>
	[Parameter]
	public Func<TItem, string?, bool>? DisplayFilter { get; set; }

	/// <summary>
	/// A function to determine whether two bound selection values are equal.
	/// </summary>
	[Parameter]
	public Func<TValue, TValue?, bool> AreEqual { get; set; } = EqualityComparer<TValue>.Default.Equals;

	/// <summary>
	/// An icon to display within the input.
	/// </summary>
	[Parameter]
	public string? Icon { get; set; } = "search";

	/// <summary>
	/// Applies styles to the input according to the selected options.
	/// </summary>
	[Parameter]
	public InputStatus DisplayStatus { get; set; }

	/// <summary>
	/// The configuration options to apply to the component.
	/// </summary>
	[Parameter]
	public InputAutocompleteOptions Options { get; set; } =
		InputAutocompleteOptions.TypePopout |
		InputAutocompleteOptions.ClickPopout |
		InputAutocompleteOptions.PopoutBottom |
		InputAutocompleteOptions.PopoutLeft |
		InputAutocompleteOptions.UseAutomaticStatusColors;

	/// <summary>
	/// Fires with the oninput event just before updating the value of the input.
	/// </summary>
	[Parameter]
	public Func<string?, Task>? OnItemsRequested { get; set; }

	/// <summary>
	/// Specifies whether the up and down arrow keys open the suggestion popout and navigate highlighted items.
	/// </summary>
	/// <remarks>
	/// Set to <see langword="false"/> when embedding the input inside a container, such as a table or grid, that handles arrow-key focus navigation.
	/// </remarks>
	[Parameter]
	public bool UseArrowKeyNavigation { get; set; } = true;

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

	private static readonly string[] Filter = ["class", "dropdown-class", "dropdown-trigger-class", "dropdown-menu-class", "dropdown-item-class", "tag-class"];
	private static readonly string[] EventFilter = ["oninput", "onclick", "onkeydown", "onkeyup"];
	private static readonly string[] CombinedFilter = [.. Filter, .. EventFilter, "onfocus", "onblur"];

	private static readonly Type UnderlyingItemType = Nullable.GetUnderlyingType(typeof(TItem)) ?? typeof(TItem);
	private static readonly Type UnderlyingType = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);

	/// <summary>
	/// Indicates items can be used as bound values directly, without a <see cref="ValueSelector"/>.
	/// </summary>
	/// <remarks>
	/// True when <typeparamref name="TItem"/> is assignable to <typeparamref name="TValue"/>, ignoring nullability.
	/// This permits identity binding as well as binding a derived or implementing item type to a base class or interface value type.
	/// </remarks>
	private static readonly bool UsesDirectAssignment = UnderlyingType.IsAssignableFrom(UnderlyingItemType);
	private ILogger<InputAutocompleteMultiple<TItem, TValue>>? Logger;

	private bool IsPopoutDisplayed;
	private TValue? HighlightedValue;
	private string? InputValue;
	private readonly List<TItem> CachedItems = [];

	private bool OnBlurPreventDefault;
	private bool? RegisteredUseArrowKeyNavigation;
	private static readonly string[] ActionKeys = ["Escape", "Enter"];
	private static readonly string[] ArrowKeys = ["ArrowDown", "ArrowUp"];
	private static readonly string[] DefaultKeys = [.. ActionKeys, .. ArrowKeys];

	private string[] PreventDefaultKeys => UseArrowKeyNavigation ? DefaultKeys : ActionKeys;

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

	private string DropDownCssClass
	{
		get
		{
			var css = "dropdown dropdown-block";

			if (IsPopoutDisplayed && AdditionalAttributes.IsDisabled() == false)
				css += " is-active";

			if (Options.HasFlag(InputAutocompleteOptions.PopoutTop))
				css += " is-up";

			if (Options.HasFlag(InputAutocompleteOptions.PopoutRight))
				css += " is-right";

			if (Options.HasFlag(InputAutocompleteOptions.HoverPopout))
				css += " is-hoverable";

			return string.Join(' ', css, AdditionalAttributes.GetValue("dropdown-class"));
		}
	}

	private string DropDownTriggerCssClass => string.Join(' ', "dropdown-trigger", AdditionalAttributes.GetValue("dropdown-trigger-class"));

	private string DropDownMenuCssClass => string.Join(' ', "dropdown-menu p-0", AdditionalAttributes.GetValue("dropdown-menu-class"));

	private string TagCssClass
	{
		get
		{
			var css = string.Join(' ', "tag", "mr-1", "mb-1", AdditionalAttributes.GetValue("tag-class"));

			if (CssClassHelper.ContainsColorClass(css) == false)
				css += " is-success";

			return css;
		}
	}

	/// <inheritdoc />
	protected override void OnInitialized()
	{
		// Get services
		Logger = ServiceProvider.GetService<ILogger<InputAutocompleteMultiple<TItem, TValue>>>();

		// Validation
		if (Options.HasAnyFlag(InputAutocompleteOptions.ClickPopout | InputAutocompleteOptions.TypePopout | InputAutocompleteOptions.HoverPopout) == false)
			Logger?.LogWarning("Must set at least one of ClickPopout, TypePopout, or HoverPopout for InputAutocompleteMultiple to work correctly.");

		// Set required options
		if (Options.HasAnyFlag(InputAutocompleteOptions.AutoSelectOnExit | InputAutocompleteOptions.AutoSelectOnInput) == false && Options.HasAnyFlag(InputAutocompleteOptions.AutoSelectCurrent | InputAutocompleteOptions.AutoSelectExact | InputAutocompleteOptions.AutoSelectClosest))
			Options |= InputAutocompleteOptions.AutoSelectOnExit;

		// Unset invalid options
		if (Options.HasFlag(InputAutocompleteOptions.PopoutLeft | InputAutocompleteOptions.PopoutRight))
			Options &= ~InputAutocompleteOptions.PopoutRight;

		if (Options.HasFlag(InputAutocompleteOptions.PopoutTop | InputAutocompleteOptions.PopoutBottom))
			Options &= ~InputAutocompleteOptions.PopoutTop;

		if (Options.HasFlag(InputAutocompleteOptions.AutoSelectCurrent | InputAutocompleteOptions.AutoSelectExact))
			Options &= ~InputAutocompleteOptions.AutoSelectCurrent;

		if (Options.HasFlag(InputAutocompleteOptions.AutoSelectCurrent | InputAutocompleteOptions.AutoSelectClosest))
			Options &= ~InputAutocompleteOptions.AutoSelectClosest;

		if (Options.HasFlag(InputAutocompleteOptions.AutoSelectExact | InputAutocompleteOptions.AutoSelectClosest))
			Options &= ~InputAutocompleteOptions.AutoSelectClosest;

		// Set starting values
		if (Value != null && Value.Count > 0)
			HighlightedValue = Value[^1];
	}

	/// <inheritdoc />
	/// <exception cref="InvalidOperationException">A selector is missing when items cannot be assigned to the value type, ignoring nullability.</exception>
	protected override void OnParametersSet()
	{
		base.OnParametersSet();

		if (ValueSelector == null && UsesDirectAssignment == false)
			throw new InvalidOperationException($"{nameof(ValueSelector)} is required when {nameof(TItem)} is not assignable to {nameof(TValue)}. {nameof(TItem)} was '{typeof(TItem).AssemblyQualifiedName}' and {nameof(TValue)} was '{typeof(TValue).AssemblyQualifiedName}'.");

		UpdateCachedItems();
	}

	/// <inheritdoc />
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		await base.OnAfterRenderAsync(firstRender);

		if (Element != null && Element.Value.Id != null && RegisteredUseArrowKeyNavigation != UseArrowKeyNavigation)
		{
			await JsRuntime.RegisterKeyDownPreventDefault(Element.Value, PreventDefaultKeys);

			RegisteredUseArrowKeyNavigation = UseArrowKeyNavigation;
		}
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (Element != null && Element.Value.Id != null)
		{
			try
			{
				await JsRuntime.UnregisterKeyDownPreventDefault(Element.Value);
			}
			catch (Exception e) when (e is JSDisconnectedException or TaskCanceledException or ObjectDisposedException) { }
		}

		((IDisposable)this).Dispose();
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc />
	protected override bool TryParseValueFromString(string? value, [MaybeNullWhen(false)] out List<TValue> result, [NotNullWhen(false)] out string? validationErrorMessage)
	{
		result = Value ?? [];
		validationErrorMessage = null;

		return true;
	}

	private async Task OnFocus(FocusEventArgs args)
	{
		if (Options.HasFlag(InputAutocompleteOptions.ClickPopout) && Items.Any())
			IsPopoutDisplayed = true;

		await AdditionalAttributes.InvokeEventCallbackAsync("onfocus", args);
	}

	private async Task OnBlur(FocusEventArgs args)
	{
		if (OnBlurPreventDefault)
			return;

		IsPopoutDisplayed = false;

		await AdditionalAttributes.InvokeEventCallbackAsync("onblur", args);
	}

	private void OnClick(MouseEventArgs args)
	{
		if (Options.HasFlag(InputAutocompleteOptions.ClickPopout) && Items.Any())
			IsPopoutDisplayed = true;
	}

	private async Task OnInput(ChangeEventArgs args)
	{
		if (Options.HasFlag(InputAutocompleteOptions.TypePopout) && Items.Any())
			IsPopoutDisplayed = true;

		var changed = args.Value?.ToString();

		if (OnItemsRequested != null)
			await OnItemsRequested.Invoke(changed);

		InputValue = changed;
	}

	private void OnKeyUp(KeyboardEventArgs args)
	{
		if (args.Key == "Enter")
		{
			var match = GetMatch(InputValue, InputAutocompleteOptions.AutoSelectCurrent);
			OnItemSelected(match.match, success: match.success);
		}

		if (ActionKeys.Contains(args.Key))
			IsPopoutDisplayed = false;
	}

	private void OnKeyDown(KeyboardEventArgs args)
	{
		if (UseArrowKeyNavigation)
		{
			if (Options.HasFlag(InputAutocompleteOptions.TypePopout) && Items.Any() && ArrowKeys.Contains(args.Key))
				IsPopoutDisplayed = true;

			if (IsPopoutDisplayed && args.Key == "ArrowDown")
				HighlightNext();
			else if (IsPopoutDisplayed && args.Key == "ArrowUp")
				HighlightPrevious();
		}

		if (IsPopoutDisplayed && args.Key == "Tab")
		{
			if (Options.HasFlag(InputAutocompleteOptions.AutoSelectOnExit))
			{
				var match = GetMatch(InputValue, InputAutocompleteOptions.AutoSelectCurrent);
				OnItemSelected(match.match, success: match.success);
			}
			else
			{
				IsPopoutDisplayed = false;
			}
		}
	}

	private void OnMouseDown(MouseEventArgs args)
	{
		OnBlurPreventDefault = true;
	}

	private void OnMouseUp(MouseEventArgs args)
	{
		OnBlurPreventDefault = false;
	}

	private void OnItemSelected(TItem item)
	{
		var value = GetValue(item);

		CacheItem(item, value);
		OnItemSelected(value, true, true, false);
	}

	private void OnItemSelected(TValue? value, bool close = true, bool success = true, bool updateCache = true)
	{
		var changed = false;

		if (value != null)
		{
			CurrentValue ??= [];

			if (Options.HasFlag(InputAutocompleteOptions.AllowSameItem) || Value!.Any(x => AreEqual(x, value)) == false)
			{
				if (updateCache)
					UpdateCachedItem(value);

				Value!.Add(value);
				HighlightedValue = value;

				changed = true;
			}
		}

		InputValue = null;

		if (changed && Value != null)
			_ = ValueChanged.InvokeAsync(Value);

		EditContext.Validate();
		EditContext.NotifyFieldChanged(FieldIdentifier);

		if (close)
			IsPopoutDisplayed = false;

		if (Options.HasFlag(InputAutocompleteOptions.UseAutomaticStatusColors))
		{
			ResetStatus();
			DisplayStatus |= success ? InputStatus.BackgroundSuccess : InputStatus.BackgroundDanger;
		}
	}

	private void OnItemRemoved(int index)
	{
		if (Value == null || index < 0 || index >= Value.Count)
			return;

		var remove = Value[index];

		Value.RemoveAt(index);

		if (UsesDirectAssignment == false && Value.Any(x => AreEqual(x, remove)) == false)
			CachedItems.RemoveAll(x => AreEqual(GetValue(x), remove));

		_ = ValueChanged.InvokeAsync(Value);

		EditContext.NotifyFieldChanged(FieldIdentifier);

		if (Options.HasFlag(InputAutocompleteOptions.UseAutomaticStatusColors))
		{
			ResetStatus();
			DisplayStatus |= InputStatus.BackgroundSuccess;
		}
	}

	private IEnumerable<TItem> GetDisplayItems()
	{
		if (DisplayFilter != null && InputValue != null && DisplayCount > 0)
			return Items.Where(x => DisplayFilter.Invoke(x, InputValue)).Take(DisplayCount.Value);
		else if (DisplayFilter != null && InputValue != null)
			return Items.Where(x => DisplayFilter.Invoke(x, InputValue));
		else if (DisplayCount > 0)
			return Items.Take(DisplayCount.Value);
		else
			return Items;
	}

	private void HighlightNext()
	{
		if (HighlightedValue == null)
		{
			var highlighted = GetDisplayItems().FirstOrDefault();

			HighlightedValue = highlighted != null ? GetValue(highlighted) : default;
			return;
		}

		TItem? next = default;
		TItem? first = default;
		bool takeNext = false;

		foreach (var item in GetDisplayItems())
		{
			first ??= item;

			if (takeNext)
			{
				next = item;
				break;
			}

			if (AreEqual(GetValue(item), HighlightedValue))
				takeNext = true;
		}

		next ??= first;
		HighlightedValue = next != null ? GetValue(next) : default;
	}

	private void HighlightPrevious()
	{
		if (HighlightedValue == null)
		{
			var highlighted = GetDisplayItems().LastOrDefault();

			HighlightedValue = highlighted != null ? GetValue(highlighted) : default;
			return;
		}

		TItem? previous = default;

		foreach (var item in GetDisplayItems())
		{
			if (previous != null && AreEqual(GetValue(item), HighlightedValue))
				break;

			previous = item;
		}

		HighlightedValue = previous != null ? GetValue(previous) : default;
	}

	private void ResetStatus()
	{
		DisplayStatus &= ~InputStatus.BackgroundDanger;
		DisplayStatus &= ~InputStatus.BackgroundWarning;
		DisplayStatus &= ~InputStatus.BackgroundSuccess;
	}

	private (bool success, TValue? match) GetMatch(string? display, InputAutocompleteOptions? matchType = null)
	{
		if (matchType == null)
		{
			if (Options.HasFlag(InputAutocompleteOptions.AutoSelectCurrent))
				matchType = InputAutocompleteOptions.AutoSelectCurrent;
			else if (Options.HasFlag(InputAutocompleteOptions.AutoSelectExact))
				matchType = InputAutocompleteOptions.AutoSelectExact;
			else if (Options.HasFlag(InputAutocompleteOptions.AutoSelectClosest))
				matchType = InputAutocompleteOptions.AutoSelectClosest;
		}

		TItem? match = default;

		if (matchType == InputAutocompleteOptions.AutoSelectCurrent && HighlightedValue != null)
			return (true, HighlightedValue);
		else if (matchType == InputAutocompleteOptions.AutoSelectExact)
			match = GetDisplayItems().FirstOrDefault(x => string.Equals(DisplayValue(x), display, StringComparison.OrdinalIgnoreCase));
		else if (matchType == InputAutocompleteOptions.AutoSelectClosest)
			match = GetDisplayItems().OrderBy(x => string.Compare(DisplayValue(x), display, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();

		if (match != null)
		{
			var value = GetValue(match);

			CacheItem(match, value);
			return (true, value);
		}

		return (false, default);
	}

	private void CacheItem(TItem item, TValue value)
	{
		if (UsesDirectAssignment || CachedItems.Contains(item))
			return;

		if (CachedItems.Any(x => AreEqual(GetValue(x), value)) == false)
			CachedItems.Add(item);
	}

	private void UpdateCachedItem(TValue? value)
	{
		if (UsesDirectAssignment || value == null)
			return;

		if (CachedItems.Any(x => AreEqual(GetValue(x), value)))
			return;

		foreach (var item in Items)
		{
			if (AreEqual(GetValue(item), value))
			{
				CachedItems.Add(item);
				return;
			}
		}
	}

	private void UpdateCachedItems()
	{
		if (UsesDirectAssignment)
			return;

		if (CurrentValue == null || CurrentValue.Count == 0)
		{
			CachedItems.Clear();
			return;
		}

		for (var i = CachedItems.Count - 1; i >= 0; i--)
			if (CurrentValue.Any(x => AreEqual(GetValue(CachedItems[i]), x)) == false)
				CachedItems.RemoveAt(i);

		if (CachedItems.Count == CurrentValue.Count)
			return;

		var missing = CurrentValue.Where(x => x != null && CachedItems.Any(y => AreEqual(GetValue(y), x)) == false).ToList();

		if (missing.Count == 0)
			return;

		foreach (var item in Items)
		{
			var value = GetValue(item);

			if (missing.RemoveAll(x => AreEqual(value, x)) > 0)
			{
				CachedItems.Add(item);

				if (missing.Count == 0)
					return;
			}
		}
	}

	private string GetDropDownItemCssClass(TItem item)
	{
		var css = "dropdown-item is-clickable";

		if (HighlightedValue != null || CurrentValue != null)
		{
			var value = GetValue(item);

			if (HighlightedValue != null && AreEqual(value, HighlightedValue))
				css += " has-background-default";

			if (CurrentValue != null && CurrentValue.Any(x => AreEqual(value, x)) == true)
				css += " has-text-success";
		}

		return string.Join(' ', css, AdditionalAttributes.GetValue("dropdown-item-class"));
	}

	private TValue GetValue(TItem item)
	{
		if (ValueSelector != null)
			return ValueSelector(item);

		if (UsesDirectAssignment)
			return (TValue)(object?)item!;

		throw new InvalidOperationException($"{nameof(ValueSelector)} is required when {nameof(TItem)} is not assignable to {nameof(TValue)}. {nameof(TItem)} was '{typeof(TItem).AssemblyQualifiedName}' and {nameof(TValue)} was '{typeof(TValue).AssemblyQualifiedName}'.");
	}

	private string GetItemDisplayValue(TValue value)
	{
		if (UsesDirectAssignment)
			return DisplayValue((TItem)(object?)value!);

		foreach (var item in CachedItems)
			if (AreEqual(GetValue(item), value))
				return DisplayValue(item);

		foreach (var item in Items)
			if (AreEqual(GetValue(item), value))
				return DisplayValue(item);

		return string.Empty;
	}
}
