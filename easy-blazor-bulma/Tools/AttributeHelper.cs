using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using System.Globalization;

namespace easy_blazor_bulma;

/// <summary>
/// Contains methods to assist with parsing attribute values in components.
/// </summary>
public static class AttributeHelper
{
	/// <summary>
	/// Looks for the provided HTML attribute value and returns its value as a string.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	/// <param name="selector">The HTML attribute name to return.</param>
	public static string? GetValue(this IReadOnlyDictionary<string, object>? attributes, string selector)
	{
		if (attributes == null)
			return null;
		else if (attributes.TryGetValue(selector, out var value) && string.IsNullOrWhiteSpace(Convert.ToString(value, CultureInfo.InvariantCulture)) == false)
			return value.ToString();
		else
			return null;
	}

	/// <summary>
	/// Returns all values in the provided collection except those with keys specified in the filter.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	/// <param name="filter">The items in the collection to ignore.</param>
	public static IReadOnlyDictionary<string, object>? GetFilteredAttributes(this IReadOnlyDictionary<string, object>? attributes, string[] filter) => attributes.GetFilteredAttributes(filter, false);

	/// <summary>
	/// Returns values in the provided collection filtered as per the specified parameters.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	/// <param name="prefix">The text to match keys in the collection with.</param>
	/// <param name="matching">Specifies whether to return those that match the prefix or those that do not match.</param>
	public static IReadOnlyDictionary<string, object>? GetFilteredAttributes(this IReadOnlyDictionary<string, object>? attributes, string prefix, bool matching)
	{
		if (prefix.EndsWith('-') == false)
			prefix += '-';

		if (attributes == null)
			return null;
		else if (matching)
			return attributes.Where(x => x.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToDictionary(x => x.Key, x => x.Value);
		else
			return attributes.Where(x => x.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == false).ToDictionary(x => x.Key, x => x.Value);
	}

	/// <summary>
	/// Returns values in the provided collection filtered as per the specified parameters.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	/// <param name="filter">The items in the collection to match against.</param>
	/// <param name="matching">Specifies whether to return those that match the filter or those that do not match.</param>
	public static IReadOnlyDictionary<string, object>? GetFilteredAttributes(this IReadOnlyDictionary<string, object>? attributes, string[] filter, bool matching)
	{
		if (attributes == null || (filter.Length == 0 && matching))
			return null;
		else if (filter.Length == 0)
			return attributes;
		else
			return attributes.Where(x => filter.Contains(x.Key, StringComparer.OrdinalIgnoreCase) == matching).ToDictionary(x => x.Key, x => x.Value);
	}

	/// <summary>
	/// Returns values in the provided collection filtered as per the specified parameters.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	/// <param name="prefix">The text to match keys in the collection with.</param>
	/// <param name="filter">The items in the collection to match against.</param>
	/// <param name="matching">Specifies whether to return those that match the filter or those that do not match.</param>
	public static IReadOnlyDictionary<string, object>? GetFilteredAttributes(this IReadOnlyDictionary<string, object>? attributes, string prefix, string[] filter, bool matching)
	{
		if (prefix.EndsWith('-') == false)
			prefix += '-';

		if (attributes == null)
			return null;
		else if (filter.Length == 0 && matching)
			return attributes.Where(x => x.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToDictionary(x => x.Key, x => x.Value);
		else if (filter.Length == 0)
			return attributes.Where(x => x.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == false).ToDictionary(x => x.Key, x => x.Value);
		else
			return attributes.Where(x => (filter.Contains(x.Key, StringComparer.OrdinalIgnoreCase) || x.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) == matching).ToDictionary(x => x.Key, x => x.Value);
	}

	/// <summary>
	/// Returns all values in the provided collection and replaces any instances of readonly with disabled.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	public static IReadOnlyDictionary<string, object>? ConvertReadonlyToDisabled(this IReadOnlyDictionary<string, object>? attributes)
	{
		if (attributes == null)
			return null;
		else if (attributes.Any(x => x.Key == "readonly"))
			return attributes.Append(new KeyValuePair<string, object>("disabled", "disabled")).Where(x => x.Key != "readonly").ToDictionary(x => x.Key, x => x.Value);
		else
			return attributes;
	}

	/// <summary>
	/// Checks to see whether the provided collection contains any readonly or disabled attributes.
	/// </summary>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	public static bool IsDisabled(this IReadOnlyDictionary<string, object>? attributes) => attributes != null && attributes.Any(x => x.Key == "readonly" || (x.Key == "disabled" && (string.Equals(x.Value.ToString(), "disabled", StringComparison.OrdinalIgnoreCase) || string.Equals(x.Value.ToString(), "true", StringComparison.OrdinalIgnoreCase))));

	/// <summary>
	/// Invokes an <see cref="EventCallback{TValue}"/> or <see cref="EventCallback"/> stored in the attribute dictionary.
	/// </summary>
	/// <typeparam name="TEventArgs">The event argument type.</typeparam>
	/// <param name="attributes">The collection containing HTML attribute data.</param>
	/// <param name="name">The event attribute name (e.g. <c>"onchange"</c>).</param>
	/// <param name="args">The event arguments to pass to the callback.</param>
	/// <remarks>
	/// Useful for enabling <see cref="InputBase{T}"/> implementations to invoke event callbacks used within themselves.
	/// For example, <see cref="InputDateTime{TValue}"/> binds to onfocus, so normally a user supplied onfocus callback would not be invoked.
	/// </remarks>
	public static Task InvokeEventCallbackAsync<TEventArgs>(this IReadOnlyDictionary<string, object>? attributes, string name, TEventArgs args)
	{
		if (attributes == null)
			return Task.CompletedTask;

		foreach (var pair in attributes.Where(x => x.Key == name))
		{
			if (pair.Value is EventCallback<TEventArgs> typed)
				return typed.InvokeAsync(args);
			else if (pair.Value is EventCallback callback)
				return callback.InvokeAsync(args);
			else
				break;
		}

		return Task.CompletedTask;
	}
}
