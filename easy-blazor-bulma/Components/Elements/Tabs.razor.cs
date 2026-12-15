using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Linq.Expressions;

namespace easy_blazor_bulma;

/// <summary>
/// Simple responsive horizontal navigation tabs, with different styles.
/// </summary>
/// <remarks>
/// <see href="https://bulma.io/documentation/components/tabs/">Bulma Documentation</see>
/// </remarks>
public partial class Tabs : ComponentBase
{
	/// <summary>
	/// The name of the tab that is currently displayed.
	/// </summary>
	[Parameter]
	public string? Active { get; set; }

	/// <summary>
	/// Expression for manual binding to <see cref="Active"/>.
	/// </summary>
	[Parameter]
	public Expression<Func<string?>>? ActiveExpression { get; set; }

	/// <summary>
	/// Event that occurs when <see cref="Active"/> is modified.
	/// </summary>
	[Parameter]
	public EventCallback<string?> ActiveChanged { get; set; }

    /// <summary>
    /// Positions the tab bar in the center of the area when true.
    /// </summary>
    [Parameter]
	public bool IsCentered { get; set; } = true;

    /// <summary>
    /// Style to use the more classic style with borders for elements in the tab bar.
    /// </summary>
    [Parameter]
    public bool IsBoxed { get; set; }

    /// <summary>
    /// Style to use mutually exclusive tabs (like radio buttons) for elements in the tab bar.
    /// </summary>
    [Parameter]
    public bool IsToggle { get; set; } = true;

    /// <summary>
    /// Style to round the first and last elements in the tab bar. Requires <see cref="IsToggle"/> to be true.
    /// </summary>
    [Parameter]
	public bool IsRounded { get; set; } = true;

	/// <summary>
	/// Automatically selects the first tab when no <see cref="Active"/> tab is specified.
	/// </summary>
	[Parameter]
	public bool AutoSelectFirstTab { get; set; } = true;

	/// <summary>
	/// Event that occurs when an item in the tab bar is clicked.
	/// </summary>
	[Parameter]
	public EventCallback<Tab> OnTabClicked { get; set; }

    /// <summary>
    /// The content to display within the tab bar. Can contain <see cref="Tab"/> elements, as well as other components and markup.
    /// </summary>
    [Parameter]
	public RenderFragment? ChildContent { get; set; }

	/// <summary>
	/// Any additional attributes applied directly to the component.
	/// </summary>
	[Parameter(CaptureUnmatchedValues = true)]
	public Dictionary<string, object>? AdditionalAttributes { get; set; }

    private readonly string[] Filter = ["class"];

    [Inject]
	private IServiceProvider ServiceProvider { get; init; } = default!;

    private readonly List<Tab> Children = [];
	private ILogger<Tabs>? Logger;

	/// <summary>
	/// The index of the currently active tab.
	/// </summary>
	/// <remarks>
	/// Serves as a zero-based identifier for the active tab within the component. A value of -1 indicates that no tab is currently active.
	/// </remarks>
	public int ActiveIndex { get; internal set; } = -1;

	private string MainCssClass
	{
		get
		{
            var css = "tabs is-size-6";

			if (IsCentered)
				css += " is-centered";

			if (IsBoxed)
				css += " is-boxed";
			else if (IsToggle)
				css += " is-toggle";

			if (IsToggle && IsRounded)
				css += " is-toggle-rounded";

            return string.Join(' ', css, AdditionalAttributes.GetValue("class"));
        }
	}

	/// <inheritdoc/>
	protected override void OnInitialized()
	{
		Logger = ServiceProvider.GetService<ILogger<Tabs>>();
	}

	/// <inheritdoc/>
	public override async Task SetParametersAsync(ParameterView parameters)
	{
		var previous = Active;
		var indexed = Children.FirstOrDefault(x => x.Index == ActiveIndex)?.Name;

		if (parameters.TryGetValue<string?>(nameof(Active), out var active) && active != previous && active != indexed)
			ActiveIndex = string.IsNullOrEmpty(active) == false ? Children.FirstOrDefault(x => x.Name == active)?.Index ?? -1 : -1;

		await base.SetParametersAsync(parameters);
	}

	internal async Task AddChild(Tab tab)
	{
		if (string.IsNullOrEmpty(tab.Name))
		{
			Logger?.LogError("Tabs must have a name assigned.");
			return;
		}

		tab.Index = Children.Count != 0 ? Children.Max(x => x.Index) + 1 : 0;
		Children.Add(tab);

		if (string.IsNullOrEmpty(Active))
		{
			if (AutoSelectFirstTab && ActiveIndex == -1 && Children.Count == 1)
			{
				ActiveIndex = tab.Index;

				if (ActiveChanged.HasDelegate)
					await ActiveChanged.InvokeAsync(tab.Name);
			}
		}
		else if (tab.Name == Active)
		{
			ActiveIndex = tab.Index;
		}

		StateHasChanged();
	}

	internal async Task RemoveChild(Tab tab)
	{
		var child = Children.FirstOrDefault(x => x.Index == tab.Index);

		if (child == null)
		{
			Logger?.LogError("Could not find tab to remove with name {name}.", tab.Name);
			return;
		}

		Children.Remove(child);

		if (ActiveIndex == child.Index)
		{
			if (AutoSelectFirstTab && Children.Count > 0)
			{
				ActiveIndex = Children[0].Index;

				if (ActiveChanged.HasDelegate)
					await ActiveChanged.InvokeAsync(Children[0].Name);
			}
			else
			{
				ActiveIndex = -1;

				if (ActiveChanged.HasDelegate)
					await ActiveChanged.InvokeAsync(null);
			}
		}

		StateHasChanged();
	}

	private async Task OnSelectionChanged(Tab tab)
	{
		if (tab.AdditionalAttributes != null && tab.AdditionalAttributes.Any(x => x.Key == "disabled" && (x.Value.ToString() == "disabled" || x.Value.ToString() == "true")))
			return;

		if (OnTabClicked.HasDelegate)
			await OnTabClicked.InvokeAsync(tab);

		if (ActiveIndex != tab.Index)
		{
			ActiveIndex = tab.Index;

			if (ActiveChanged.HasDelegate)
				await ActiveChanged.InvokeAsync(tab.Name);
		}
	}

	private string GetChildCssClass(Tab tab)
	{
        string? css;

        if (tab.Index == 0)
			css = "mr-1";
		else if (tab.Index == Children.Count - 1)
			css = "ml-1";
		else
			css = "mx-1";

		if (ActiveIndex == tab.Index)
			css += " is-active";

        return string.Join(' ', css, tab.AdditionalAttributes.GetValue("class"));
    }
}
