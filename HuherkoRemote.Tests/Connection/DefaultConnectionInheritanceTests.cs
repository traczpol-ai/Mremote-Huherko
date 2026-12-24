using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using NUnit.Framework;


namespace HuherkoRemote.Tests.Connection
{
	public class DefaultConnectionInheritanceTests
    {
		private Dictionary<PropertyInfo, object> _originalDefaults;

		// The defaults are process-wide and every new ConnectionInfo takes its inheritance from them.
		// They are saved without LoadFrom and SaveTo, which are what these tests check.
		[SetUp]
		public void SaveDefaults()
		{
			_originalDefaults = DefaultConnectionInheritance.Instance.GetProperties()
				.ToDictionary(property => property, property => property.GetValue(DefaultConnectionInheritance.Instance));
		}

		[TearDown]
		public void RestoreDefaults()
		{
			foreach (var (property, value) in _originalDefaults)
				property.SetValue(DefaultConnectionInheritance.Instance, value);
		}

	    [TestCaseSource(nameof(GetInheritanceProperties))]
		public void LoadingDefaultInheritanceUpdatesAllProperties(PropertyInfo property)
        {
			var inheritanceSource = new ConnectionInfoInheritance(new ConnectionInfo(), true);
            inheritanceSource.TurnOnInheritanceCompletely();
	        DefaultConnectionInheritance.Instance.TurnOffInheritanceCompletely();

            DefaultConnectionInheritance.Instance.LoadFrom(inheritanceSource);

	        var valueInDestination = property.GetValue(DefaultConnectionInheritance.Instance);
	        var valueInSource = property.GetValue(inheritanceSource);
	        Assert.That(valueInDestination, Is.EqualTo(valueInSource));
		}

		[TestCaseSource(nameof(GetInheritanceProperties))]
		public void SavingDefaultInheritanceExportsAllProperties(PropertyInfo property)
        {
			var saveTarget = new ConnectionInfoInheritance(new ConnectionInfo(), true);
	        saveTarget.TurnOffInheritanceCompletely();
	        DefaultConnectionInheritance.Instance.TurnOnInheritanceCompletely();

	        DefaultConnectionInheritance.Instance.SaveTo(saveTarget);

	        var valueInDestination = property.GetValue(saveTarget);
	        var valueInSource = property.GetValue(DefaultConnectionInheritance.Instance);
	        Assert.That(valueInDestination, Is.EqualTo(valueInSource));
		}

        [Test]
        public void NewInheritanceInstancesCreatedWithDefaultInheritanceValues()
        {
            DefaultConnectionInheritance.Instance.Domain = true;
            var inheritanceInstance = new ConnectionInfoInheritance(new ConnectionInfo());
            Assert.That(inheritanceInstance.Domain, Is.True);
        }

		[TestCaseSource(nameof(GetInheritanceProperties))]
		public void NewInheritanceInstancesCreatedWithAllDefaultInheritanceValues(PropertyInfo property)
        {
            DefaultConnectionInheritance.Instance.TurnOnInheritanceCompletely();
            var inheritanceInstance = new ConnectionInfoInheritance(new ConnectionInfo());

			var valueInDestination = property.GetValue(inheritanceInstance);
	        var valueInSource = property.GetValue(DefaultConnectionInheritance.Instance);
	        Assert.That(valueInDestination, Is.EqualTo(valueInSource));
		}

		[TestCaseSource(nameof(GetInheritanceProperties))]
		public void EveryInheritanceFlagHasASettingForItsDefault(PropertyInfo property)
		{
			Assert.That(typeof(Settings).GetProperty("InhDefault" + property.Name), Is.Not.Null);
		}

	    private static IEnumerable<PropertyInfo> GetInheritanceProperties()
	    {
		    return new ConnectionInfoInheritance(new ConnectionInfo(), true).GetProperties();
	    }
	}
}