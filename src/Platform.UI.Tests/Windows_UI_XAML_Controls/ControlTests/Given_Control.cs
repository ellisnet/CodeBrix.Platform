using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CodeBrix.Platform.UI.Tests.ControlTests //Was previously: Uno.UI.Tests.ControlTests
{
	[TestClass]
	public partial class Given_Control
	{
		[TestMethod]
		public void When_ManuallyApplyTemplate()
		{
			var current = FeatureConfiguration.Control.UseLegacyLazyApplyTemplate;
			try
			{
				FeatureConfiguration.Control.UseLegacyLazyApplyTemplate = true;
				var templatedRoot = default(UIElement);
				var sut = new MyControl
				{
					Template = new ControlTemplate(() => templatedRoot = new Grid())
				};

				Assert.IsNull(sut.TemplatedRoot);
				Assert.IsNull(templatedRoot);

				new Grid().Children.Add(sut); // This kind-of simulate that the control is in the visual tree.

				Assert.IsNull(sut.TemplatedRoot);
				Assert.IsNull(templatedRoot);

				var applied = sut.ApplyTemplate();

				Assert.IsTrue(applied);
				Assert.IsNotNull(sut.TemplatedRoot);
				Assert.AreSame(templatedRoot, sut.TemplatedRoot);
			}
			finally
			{
				FeatureConfiguration.Control.UseLegacyLazyApplyTemplate = current;
			}
		}

		[TestMethod]
		public void When_ManuallyApplyTemplate_OutOfVisualTree()
		{
			var current = FeatureConfiguration.Control.UseLegacyLazyApplyTemplate;
			try
			{
				FeatureConfiguration.Control.UseLegacyLazyApplyTemplate = true;
				var templatedRoot = default(UIElement);
				var sut = new MyControl
				{
					Template = new ControlTemplate(() => templatedRoot = new Grid())
				};

				Assert.IsNull(sut.TemplatedRoot);
				Assert.IsNull(templatedRoot);

				var applied = sut.ApplyTemplate();

				Assert.IsTrue(applied);
				Assert.IsNotNull(sut.TemplatedRoot);
				Assert.AreSame(templatedRoot, sut.TemplatedRoot);
			}
			finally
			{
				FeatureConfiguration.Control.UseLegacyLazyApplyTemplate = current;
			}
		}

		[TestMethod]
		public void When_GetTemplateChild_Name_Only_In_Content()
		{
			//Arrange
			var namedInContent = new Border { Name = "Part" };
			var content = new Grid();
			content.Children.Add(namedInContent);

			var sut = new ContentControl { Content = content };

			//Act
			var found = sut.GetTemplateChild("Part");

			//Assert
			Assert.IsNull(found, "GetTemplateChild must only look inside the control template, never in the content.");
		}

		[TestMethod]
		public void When_GetTemplateChild_Name_In_Template()
		{
			//Arrange
			var templatePart = default(Border);
			var sut = new ContentControl
			{
				Template = new ControlTemplate(() =>
				{
					var root = new Grid();
					templatePart = new Border { Name = "Part" };
					root.Children.Add(templatePart);
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var found = sut.GetTemplateChild("Part");

			//Assert
			Assert.IsNotNull(templatePart);
			Assert.AreSame(templatePart, found);
		}

		[TestMethod]
		public void When_GetTemplateChild_Name_In_Content_Shown_By_Template_Presenter()
		{
			//Arrange - a Frame's shape: the template presents the content (a page holding its own "BackButton")
			var page = new Grid();
			var pageButton = new Button { Name = "BackButton" };
			page.Children.Add(pageButton);

			var sut = new ContentControl
			{
				Content = page,
				Template = new ControlTemplate(() =>
				{
					var root = new Border();
					root.Child = new ContentPresenter { Content = page };
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var found = sut.GetTemplateChild("BackButton");

			//Assert - a plain FindName from the templated root does reach the page's button
			Assert.AreSame(pageButton, ((FrameworkElement)sut.TemplatedRoot).FindName("BackButton"));
			Assert.IsNull(found, "A name in the content a template presenter shows is not a template part.");
		}

		[TestMethod]
		public void When_GetTemplateChild_Name_In_Template_Beside_Presenter()
		{
			//Arrange - the template has its own part next to the presenter of a content that reuses the name
			var page = new Grid();
			var pageButton = new Button { Name = "BackButton" };
			page.Children.Add(pageButton);
			var templatePart = default(Button);

			var sut = new ContentControl
			{
				Content = page,
				Template = new ControlTemplate(() =>
				{
					//The part comes first and the presenter last, so a last-first walk meets the page's button first
					var root = new Grid();
					templatePart = new Button { Name = "BackButton" };
					root.Children.Add(templatePart);
					root.Children.Add(new ContentPresenter { Content = page });
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var found = sut.GetTemplateChild("BackButton");

			//Assert
			Assert.IsNotNull(templatePart);
			Assert.AreSame(templatePart, found);
		}

		[TestMethod]
		public void When_GetTemplateChild_Deferred_Part_Under_Template_Root()
		{
			//Arrange
			var root = default(Grid);
			var realized = default(Border);
			var sut = new ContentControl
			{
				Template = new ControlTemplate(() =>
				{
					root = new Grid();
					root.Children.Add(new Border { Name = "Other" });
					root.Children.Add(CreateDeferredPart("Part", part => realized = part));
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var realizedByTemplate = realized;
			var found = sut.GetTemplateChild("Part");

			//Assert
			Assert.IsNull(realizedByTemplate, "Applying the template must leave the part deferred.");
			Assert.IsNotNull(realized);
			Assert.AreSame(realized, found);
			CollectionAssert.Contains(root.Children.ToArray(), realized);
			Assert.IsFalse(root.Children.Any(child => child is ElementStub), "The part must have taken its placeholder's place.");
		}

		[TestMethod]
		public void When_GetTemplateChild_Deferred_Part_Deeper_In_Template()
		{
			//Arrange
			var holder = default(StackPanel);
			var realized = default(Border);
			var sut = new ContentControl
			{
				Template = new ControlTemplate(() =>
				{
					holder = new StackPanel();
					holder.Children.Add(CreateDeferredPart("Part", part => realized = part));
					var root = new Grid();
					root.Children.Add(new Border { Child = holder });
					root.Children.Add(new Border { Name = "Other" });
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var realizedByTemplate = realized;
			var found = sut.GetTemplateChild("Part");

			//Assert
			Assert.IsNull(realizedByTemplate, "Applying the template must leave the part deferred.");
			Assert.IsNotNull(realized);
			Assert.AreSame(realized, found);
			Assert.AreSame(realized, holder.Children.Single());
		}

		[TestMethod]
		public void When_GetTemplateChild_Deferred_Part_Already_Realized()
		{
			//Arrange
			var stub = default(ElementStub);
			var realizedCount = 0;
			var realized = default(Border);
			var sut = new ContentControl
			{
				Template = new ControlTemplate(() =>
				{
					stub = CreateDeferredPart("Part", part =>
					{
						realized = part;
						realizedCount++;
					});
					var root = new Grid();
					root.Children.Add(stub);
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			stub.Load = true;
			var found = sut.GetTemplateChild("Part");
			var foundAgain = sut.GetTemplateChild("Part");

			//Assert
			Assert.IsNotNull(realized);
			Assert.AreSame(realized, found);
			Assert.AreSame(realized, foundAgain);
			Assert.AreEqual(1, realizedCount);
		}

		[TestMethod]
		public void When_GetTemplateChild_Deferred_Part_Beside_Presenter()
		{
			//Arrange - the content a template presenter shows reuses the name of the template's deferred part
			var page = new Grid();
			var pageButton = new Border { Name = "BackButton" };
			page.Children.Add(pageButton);
			var realized = default(Border);

			var sut = new ContentControl
			{
				Content = page,
				Template = new ControlTemplate(() =>
				{
					//The part comes first and the presenter last, so a last-first walk meets the page's button first
					var holder = new Grid();
					holder.Children.Add(CreateDeferredPart("BackButton", part => realized = part));
					var root = new Grid();
					root.Children.Add(holder);
					root.Children.Add(new ContentPresenter { Content = page });
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var found = sut.GetTemplateChild("BackButton");

			//Assert
			Assert.AreNotSame(pageButton, found);
			Assert.IsNotNull(realized);
			Assert.AreSame(realized, found);
		}

		[TestMethod]
		public void When_GetTemplateChild_Deferred_Name_Only_In_Presented_Content()
		{
			//Arrange - the deferred element belongs to the content, not to the template
			var realized = default(Border);
			var page = new Grid();
			page.Children.Add(CreateDeferredPart("BackButton", part => realized = part));

			var sut = new ContentControl
			{
				Content = page,
				Template = new ControlTemplate(() =>
				{
					var root = new Border();
					root.Child = new ContentPresenter { Content = page };
					return root;
				}),
			};

			//Act
			sut.ApplyTemplate();
			var found = sut.GetTemplateChild("BackButton");

			//Assert
			Assert.IsNull(found, "A name in the content a template presenter shows is not a template part.");
			Assert.IsNull(realized, "Looking for a template part must not realize a deferred element of the content.");
		}

		//The shape a XAML template gives an x:Load="False" part: a placeholder that carries the part's name
		private static ElementStub CreateDeferredPart(string name, Action<Border> onRealized)
			=> new ElementStub(() =>
			{
				var part = new Border { Name = name };
				onRealized(part);
				return part;
			})
			{
				Name = name,
			};

		public partial class MyControl : Control
		{
		}
	}
}
