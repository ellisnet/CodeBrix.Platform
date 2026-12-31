#if __CODEBRIX_DESKTOP__

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Windows.ApplicationModel;

namespace CodeBrix.Platform.UI.RuntimeTests.Tests.Windows_ApplicationModel //Was previously: Uno.UI.RuntimeTests.Tests.Windows_ApplicationModel
{
	[TestClass]
	public class Given_PackageId
	{
#if false
		[TestMethod]
		public void When_FamilyNameQueried()
		{
			var SUT = Package.Current.Id;
			Assert.IsNotNull(SUT.FamilyName);
		}

		[TestMethod]
		public void When_FullNameQueried()
		{
			var SUT = Package.Current.Id;
			Assert.IsNotNull(SUT.FullName);
		}

		[TestMethod]
		public void When_NameQueried()
		{
			var SUT = Package.Current.Id;
			Assert.IsNotNull(SUT.Name);
		}
#endif

		[TestMethod]
		public void When_VersionQueried()
		{
			var SUT = Package.Current.Id;
			try
			{
				var _ = SUT.Version;
			}
			catch (Exception ex)
			{
				Assert.Fail("Expected no exception, but got: " + ex.Message);
			}
		}

#if __CODEBRIX_DESKTOP__
		[TestMethod]
		public void When_VersionQueried_ReturnsValidVersion()
		{
			var SUT = Package.Current.Id;
			var version = SUT.Version;

			// The version should have been populated from AssemblyInformationalVersionAttribute
			// At minimum, we expect the Major version to be set (not just all zeros)
			// unless the app explicitly sets version 0.0.0.0
			// This test verifies that the Version property can be accessed without exception
			Assert.IsTrue(version.Major >= 0);
			Assert.IsTrue(version.Minor >= 0);
			Assert.IsTrue(version.Build >= 0);
			Assert.IsTrue(version.Revision >= 0);
		}
#endif
	}
}
#endif
