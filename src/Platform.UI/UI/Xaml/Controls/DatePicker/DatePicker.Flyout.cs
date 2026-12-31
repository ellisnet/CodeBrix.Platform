using System;
using CodeBrix.Platform;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI;

namespace Microsoft.UI.Xaml.Controls
{
	partial class DatePicker
	{
		private static bool DEFAULT_NATIVE_STYLE = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();

		[CodeBrixOnly]
		public static DependencyProperty UseNativeStyleProperty { get; } = DependencyProperty.Register(
			"UseNativeStyle",
			typeof(bool),
			typeof(DatePicker),
			new FrameworkPropertyMetadata(DEFAULT_NATIVE_STYLE));

		/// <summary>
		/// [CodeBrixOnly] If we should use the native picker for the platform.
		/// IMPORTANT: must be set before the first time the picker is opened.
		/// </summary>
		[CodeBrixOnly]
		public bool UseNativeStyle
		{
			get => (bool)GetValue(UseNativeStyleProperty);
			set => SetValue(UseNativeStyleProperty, value);
		}

		[CodeBrixOnly]
		public static DependencyProperty UseNativeMinMaxDatesProperty { get; } = DependencyProperty.Register(
			"UseNativeMinMaxDates",
			typeof(bool),
			typeof(DatePicker),
			new FrameworkPropertyMetadata(false));

		/// <summary>
		/// [CodeBrixOnly] When using native pickers (through the UseNativeStyle property),
		/// setting this to true will interpret MinYear/MaxYear as MinDate and MaxDate.
		/// </summary>
		/// <remarks>
		/// This property has no effect when not using native pickers.
		/// </remarks>
		[CodeBrixOnly]
		public bool UseNativeMinMaxDates
		{
			get => (bool)GetValue(UseNativeMinMaxDatesProperty);
			set => SetValue(UseNativeMinMaxDatesProperty, value);
		}

		/// <summary>
		/// FlyoutPresenterStyle is an CodeBrix-only property to allow the styling of the DatePicker's FlyoutPresenter.
		/// </summary>
		[CodeBrixOnly]
		public Style FlyoutPresenterStyle
		{
			get => (Style)this.GetValue(FlyoutPresenterStyleProperty);
			set => this.SetValue(FlyoutPresenterStyleProperty, value);
		}

		[CodeBrixOnly]
		public static DependencyProperty FlyoutPresenterStyleProperty { get; } =
			DependencyProperty.Register(
				nameof(FlyoutPresenterStyle),
				typeof(Style),
				typeof(DatePicker),
				new FrameworkPropertyMetadata(
					default(Style),
					FrameworkPropertyMetadataOptions.ValueDoesNotInheritDataContext));


		private Lazy<DatePickerFlyout> _lazyFlyout;

		private DatePickerFlyout _flyout => _lazyFlyout.Value;

		private void InitPartial()
		{
#if false
			DatePickerFlyout CreateFlyout()
			{
				var f = UseNativeStyle
					? new NativeDatePickerFlyout()
					: CreateManagedDatePickerFlyout();

				f.DatePicked += OnPicked;

				return f;
			}

			_lazyFlyout = new Lazy<DatePickerFlyout>(CreateFlyout);
#elif __CROSSRUNTIME__ && !__NETSTD_REFERENCE__
			_lazyFlyout = new Lazy<DatePickerFlyout>(() =>
			{
				// UseNativeStyle has to be inside the lambda because InitPartial is called in the constructor, at which point the user didn't yet had the chance to set UseNativeStyle.
				if (UseNativeStyle && ApiExtensibility.CreateInstance<IDesktopNativeDatePickerProviderExtension>(null, out var instance))
				{
					var f = instance.CreateNativeDatePickerFlyout();
					f.DatePicked += OnPicked;

					return f;
				}
				else
				{
					return CreateManagedDatePickerFlyout();
				}
			});
#else
			_lazyFlyout = new Lazy<DatePickerFlyout>(CreateManagedDatePickerFlyout);
#endif

			void OnPicked(DatePickerFlyout snd, DatePickedEventArgs evt)
			{
				var raisedBefore = m_dateChangedRaisedCount;

				SelectedDate = evt.NewDate;
				Date = evt.NewDate;

				// Setting Date raised DateChanged already (OnDateChanged) unless the picker is still initializing (no
				// template applied yet) or the Date did not change: raise it here only then, so one pick is one event.
				if (evt.NewDate != evt.OldDate && m_dateChangedRaisedCount == raisedBefore)
				{
					DateChanged?.Invoke(this, new DatePickerValueChangedEventArgs(evt.NewDate, evt.OldDate));
				}
			}

			DatePickerFlyout CreateManagedDatePickerFlyout()
			{
				var flyout = new DatePickerFlyout();

				if (FlyoutPresenterStyle is { } style)
				{
					flyout.DatePickerFlyoutPresenterStyle = style;
				}

				flyout.DatePicked += OnPicked;

				return flyout;
			}
		}
	}
}
