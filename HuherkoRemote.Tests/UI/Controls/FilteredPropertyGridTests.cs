using System;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.UI.Controls.FilteredPropertyGrid;
using NUnit.Framework;

namespace HuherkoRemote.Tests.UI.Controls
{
	[Apartment(ApartmentState.STA)]
	public class FilteredPropertyGridTests
	{
		[Test]
		public void AllPropertiesVisibleByDefault()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new {Prop1 = "hello"};
			grid.SelectedObject = obj;

			Assert.That(grid.VisibleProperties, Is.EquivalentTo(new []{ nameof(obj.Prop1) }));
		}

		[Test]
		public void PropertiesOnTheHiddenPropertiesListAreNotShown()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world" };
			grid.HiddenProperties = new[] { nameof(obj.Prop1) };
			grid.SelectedObject = obj;

			Assert.That(grid.VisibleProperties, Is.EquivalentTo(new[] { nameof(obj.Prop2) }));
		}

		[Test]
		public void OnlyPropertiesOnTheBrowsablePropertiesListAreShown()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world" };
			grid.BrowsableProperties = new[] { nameof(obj.Prop1) };
			grid.SelectedObject = obj;

			Assert.That(grid.VisibleProperties, Is.EquivalentTo(new[] { nameof(obj.Prop1) }));
		}

		[Test]
		public void APropertyOnBothTheBrowsableAndHiddenListWillNotBeShown()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world", Prop3 = "!" };
			grid.BrowsableProperties = new[] { nameof(obj.Prop1), nameof(obj.Prop2) };
			grid.HiddenProperties = new[] { nameof(obj.Prop1) };
			grid.SelectedObject = obj;

			Assert.That(grid.VisibleProperties, Is.EquivalentTo(new[] { nameof(obj.Prop2) }));
		}

		[Test]
		public void ExceptionThrownWhenNonExistantPropertyFoundInBrowsablePropertiesList()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello" };
			grid.SelectedObject = obj;

			Assert.Throws<InvalidOperationException>(() =>
				grid.BrowsableProperties = new[] {"NonExistantProperty"});
		}

		[Test]
		public void HiddenPropertiesListCanHandleNonExistentProperties()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello" };
			grid.SelectedObject = obj;

			Assert.DoesNotThrow(() => grid.HiddenProperties = new[] { "NonExistantProperty" });
		}

		[Test]
		public void GetVisibleGridItemsReturnsAllExpandedItems()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = new{Prop3 = "world"} };
			grid.SelectedObject = obj;

			var visibleGridItems = grid.GetVisibleGridItems();

			Assert.That(visibleGridItems.Select(i => i.Label), 
				Is.EquivalentTo(new[]
				{
					nameof(obj.Prop1),
					nameof(obj.Prop2)
				}));
		}

		[Test]
		public void CanSelectGridItem()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world" };
			grid.SelectedObject = obj;

			grid.SelectGridItem(nameof(obj.Prop2));

			Assert.That(grid.SelectedGridItem.PropertyDescriptor?.Name,
				Is.EqualTo(nameof(obj.Prop2)));
		}

		[Test]
		public void FindNextGridItemPropertyReturnsTheCorrectItem()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world" };
			grid.SelectedObject = obj;

			grid.SelectGridItem(nameof(obj.Prop1));
			var nextGridItem = grid.FindNextGridItemProperty(grid.SelectedGridItem);

			Assert.That(nextGridItem?.PropertyDescriptor?.Name,
				Is.EqualTo(nameof(obj.Prop2)));
		}

		[Test]
		public void FindPreviousGridItemPropertyReturnsTheCorrectItem()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world", Prop3 = "!" };
			grid.SelectedObject = obj;

			grid.SelectGridItem(nameof(obj.Prop3));
			var nextGridItem = grid.FindPreviousGridItemProperty(grid.SelectedGridItem);

			Assert.That(nextGridItem?.PropertyDescriptor?.Name,
				Is.EqualTo(nameof(obj.Prop2)));
		}

		[Test]
		public void WalkingPastTheLastOrFirstPropertyStartsAtTheOtherEnd()
		{
			var grid = new FilteredPropertyGrid();
			var obj = new { Prop1 = "hello", Prop2 = "world" };
			grid.SelectedObject = obj;
			grid.SelectGridItem(nameof(obj.Prop2));

			grid.SelectNextGridItem();
			Assert.That(grid.SelectedGridItem.PropertyDescriptor?.Name, Is.EqualTo(nameof(obj.Prop1)));

			grid.SelectPreviousGridItem();
			Assert.That(grid.SelectedGridItem.PropertyDescriptor?.Name, Is.EqualTo(nameof(obj.Prop2)));
		}

		[Test]
		public void WalkingAnEmptyGridDoesNothing()
		{
			var grid = new FilteredPropertyGrid();

			Assert.DoesNotThrow(() => grid.SelectNextGridItem());
			Assert.DoesNotThrow(() => grid.SelectPreviousGridItem());
			Assert.That(grid.VisibleProperties, Is.Empty);
		}

		[Test]
		public void ThePartsOfAnExpandedPropertyAreWalkedThrough()
		{
			var grid = new FilteredPropertyGrid { PropertySort = PropertySort.NoSort };
			grid.SelectedObject = new Sample();
			grid.SelectGridItem(nameof(Sample.Size));
			grid.SelectedGridItem.Expanded = true;

			Assert.That(grid.GetVisibleGridItems().Select(i => i.Label),
				Is.EqualTo(new[] { nameof(Sample.Name), nameof(Sample.Size), "Width", "Height" }));
		}

		[Test]
		public void TheRowsFollowTheFiltersAfterARefresh()
		{
			var grid = new FilteredPropertyGrid();
			grid.SelectedObject = new Sample();

			grid.HiddenProperties = new[] { nameof(Sample.Name) };
			grid.Refresh();

			Assert.That(grid.GetVisibleGridItems().Select(i => i.Label), Is.EqualTo(new[] { nameof(Sample.Size) }));
		}

		[Test]
		public void PropertiesThatAreNotBrowsableAreNotShown()
		{
			var grid = new FilteredPropertyGrid();
			grid.SelectedObject = new Sample();

			Assert.That(grid.VisibleProperties, Is.EquivalentTo(new[] { nameof(Sample.Name), nameof(Sample.Size) }));
			Assert.That(grid.GetVisibleGridItems().Select(i => i.Label), Is.EquivalentTo(grid.VisibleProperties));
		}

		[Test]
		public void ValuesAreReadFromAndWrittenToTheObjectItself()
		{
			var grid = new FilteredPropertyGrid();
			var sample = new Sample { Name = "before" };
			grid.SelectedObject = sample;
			grid.SelectGridItem(nameof(Sample.Name));

			Assert.That(grid.SelectedObject, Is.SameAs(sample));
			Assert.That(grid.SelectedGridItem.Value, Is.EqualTo("before"));

			sample.Name = "changed";
			grid.ResetSelectedProperty();
			Assert.That(sample.Name, Is.EqualTo("default"));
		}

		private sealed class Sample
		{
			[DefaultValue("default")]
			public string Name { get; set; } = "default";

			public Size Size { get; set; } = new(1, 2);

			[Browsable(false)]
			public int Internal { get; set; }
		}
	}
}
