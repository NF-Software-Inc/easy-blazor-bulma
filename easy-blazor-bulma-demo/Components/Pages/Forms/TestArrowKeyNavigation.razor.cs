using easy_blazor_bulma;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace easy_blazor_bulma_demo.Components.Pages.Forms;

/// <summary>
/// Demonstrates disabling built-in arrow-key navigation and handling arrow-key focus movement via <c>onkeyup</c>.
/// </summary>
public partial class TestArrowKeyNavigation : ComponentBase
{
	[Inject]
	private IJSRuntime JsRuntime { get; init; } = default!;

	private readonly TooltipOptions TooltipDisplayMode = TooltipOptions.Right | TooltipOptions.HasArrow | TooltipOptions.Multiline;

	private readonly InputDateTimeOptions DateOptions =
		InputDateTimeOptions.NoPopout |
		InputDateTimeOptions.UseAutomaticStatusColors |
		InputDateTimeOptions.ShowDate |
		InputDateTimeOptions.ShowHours |
		InputDateTimeOptions.ShowMinutes |
		InputDateTimeOptions.ValidateTextInput;

	private readonly InputDurationOptions DurationOptions =
		InputDurationOptions.NoPopout |
		InputDurationOptions.UseAutomaticStatusColors |
		InputDurationOptions.ShowHours |
		InputDurationOptions.ShowMinutes |
		InputDurationOptions.ShowSeconds |
		InputDurationOptions.ValidateTextInput;

	private readonly InputAutocompleteOptions AutocompleteOptions =
		InputAutocompleteOptions.TypePopout |
		InputAutocompleteOptions.ClickPopout |
		InputAutocompleteOptions.PopoutBottom |
		InputAutocompleteOptions.PopoutLeft |
		InputAutocompleteOptions.UseAutomaticStatusColors |
		InputAutocompleteOptions.DisplaySelectionInInput;

	private const int TableColumns = 3;
	private static readonly string[] StackInputIds = ["stack-datetime", "stack-duration", "stack-autocomplete"];
	private static readonly string[] Categories = ["Development", "Design", "Testing", "Documentation", "Operations"];

	private readonly NavigationRow StackModel = new()
	{
		Index = 0,
		Date = DateTime.Today.AddHours(9),
		Duration = TimeSpan.FromMinutes(45),
		Category = "Development"
	};

	private readonly List<NavigationRow> TableRows =
	[
		new NavigationRow { Index = 0, Date = DateTime.Today.AddHours(8), Duration = TimeSpan.FromMinutes(30), Category = "Design" },
		new NavigationRow { Index = 1, Date = DateTime.Today.AddHours(10), Duration = TimeSpan.FromHours(1.5), Category = "Testing" },
		new NavigationRow { Index = 2, Date = DateTime.Today.AddHours(13), Duration = TimeSpan.FromMinutes(15), Category = "Documentation" }
	];

	private string LastAction = "Press an arrow key inside any input.";

	private async Task OnStackKeyUp(KeyboardEventArgs args, int index)
	{
		var delta = args.Key switch
		{
			"ArrowUp" => -1,
			"ArrowDown" => 1,
			_ => 0
		};

		if (delta == 0)
			return;

		var targetIndex = (index + delta + StackInputIds.Length) % StackInputIds.Length;
		var targetId = StackInputIds[targetIndex];

		LastAction = $"{args.Key} -> {targetId}";
		await JsRuntime.FocusElement(targetId);
	}

	private async Task OnTableKeyUp(KeyboardEventArgs args, int rowIndex, int columnIndex)
	{
		var (rowDelta, columnDelta) = args.Key switch
		{
			"ArrowUp" => (-1, 0),
			"ArrowDown" => (1, 0),
			"ArrowLeft" => (0, -1),
			"ArrowRight" => (0, 1),
			_ => (0, 0)
		};

		if (rowDelta == 0 && columnDelta == 0)
			return;

		var targetRow = (rowIndex + rowDelta + TableRows.Count) % TableRows.Count;
		var targetColumn = (columnIndex + columnDelta + TableColumns) % TableColumns;
		var targetId = GetCellId(targetRow, targetColumn);

		LastAction = $"{args.Key} -> {targetId}";
		await JsRuntime.FocusElement(targetId);
	}

	private static string GetCellId(int rowIndex, int columnIndex) => string.Create(CultureInfo.InvariantCulture, $"table-{rowIndex}-{columnIndex}");

	private sealed class NavigationRow
	{
		public int Index { get; init; }

		[Display(Name = "Date Time", Description = "DateTime input with UseArrowKeyNavigation disabled.")]
		public DateTime? Date { get; set; }

		[Display(Name = "Duration", Description = "Duration input with UseArrowKeyNavigation disabled.")]
		public TimeSpan? Duration { get; set; }

		[Display(Name = "Category", Description = "Autocomplete input with UseArrowKeyNavigation disabled.")]
		public string? Category { get; set; }
	}
}
