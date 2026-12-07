using easy_blazor_bulma;
using Microsoft.AspNetCore.Components;
using System.ComponentModel.DataAnnotations;

namespace easy_blazor_bulma_demo.Components.Pages.Forms;

public partial class TestDateTime : ComponentBase
{
	private readonly PageModel InputModel = new();
	private int FocusCount;
	private string? LastEvent;

	private readonly InputDateTimeOptions DateOnlyOptions = InputDateTimeOptions.HoverPopout |
		InputDateTimeOptions.ShowResetButton |
		InputDateTimeOptions.ShowDate |
		InputDateTimeOptions.CloseOnDateClicked;

	private readonly InputDateTimeOptions DateBelowOptions = InputDateTimeOptions.ClickPopout |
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
		InputDateTimeOptions.ValidateTextInput |
		InputDateTimeOptions.ShowFullValueBelow;

	private readonly InputDateTimeOptions PopoutInitializerOptions = InputDateTimeOptions.ClickPopout |
		InputDateTimeOptions.PopoutBottom |
		InputDateTimeOptions.PopoutLeft |
		InputDateTimeOptions.ShowNowButton |
		InputDateTimeOptions.ShowResetButton |
		InputDateTimeOptions.ShowAcceptButton |
		InputDateTimeOptions.ShowCancelButton |
		InputDateTimeOptions.UseAutomaticStatusColors |
		InputDateTimeOptions.ShowDate |
		InputDateTimeOptions.ShowHours |
		InputDateTimeOptions.ShowMinutes |
		InputDateTimeOptions.ValidateTextInput;

	private readonly TooltipOptions TooltipDisplayMode = TooltipOptions.Right | TooltipOptions.HasArrow | TooltipOptions.Multiline;

	/// <summary>
	/// Rounds a <see cref="DateTime"/> to the nearest 15-minute interval for popout initialization.
	/// </summary>
	/// <param name="value">The bound value converted to a <see cref="DateTime"/>.</param>
	private static DateTime RoundTo15Minutes(DateTime value)
	{
		var interval = TimeSpan.FromMinutes(15).Ticks;
		var roundedTicks = (long)Math.Round(value.TimeOfDay.Ticks / (double)interval, MidpointRounding.AwayFromZero) * interval;

		return value.Date.AddTicks(roundedTicks);
	}

	private void OnDateTimeFocus(Microsoft.AspNetCore.Components.Web.FocusEventArgs args)
	{
		FocusCount++;
		LastEvent = $"Date Time Test focused ({FocusCount})";
	}

	private void OnDateTimeChanged()
	{
		LastEvent = $"Date Time Test changed to {InputModel.DateTimeTest:g}";
	}

	private void ApplyExternalUpdate()
	{
		var now = DateTime.Now;

		InputModel.DateTimeTest = now.AddHours(2);
		InputModel.PopoutInitializerTest = DateTime.Today.AddHours(8).AddMinutes(22);
		InputModel.FullDateTest = now;
	}

	private class PageModel
	{
		[Display(Name = "Date Time Test", Description = "Input to test a non-nullable DateTime value.")]
		public DateTime DateTimeTest { get; set; } = DateTime.Now;

		[Display(Name = "Date Only Test", Description = "Input to test a nullable DateOnly value.")]
		public DateOnly? DateOnlyTest { get; set; }

		[Display(Name = "Full Date Test", Description = "Input to display the full DateTime below the input.")]
		public DateTime? FullDateTest { get; set; }

		[Display(Name = "Popout Initializer Test", Description = "Input with an unrounded initial time (3:34 PM) whose popout initializes to the nearest 15-minute interval (3:30 PM) with 15-minute steps.")]
		public DateTime PopoutInitializerTest { get; set; } = DateTime.Today.AddHours(15).AddMinutes(34);
	}
}
