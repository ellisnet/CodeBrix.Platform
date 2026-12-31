#if true
using System;
using CodeBrix.Platform;
using CodeBrix.Platform.Extensions;

namespace Windows.Security.Credentials;

[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
// This class is ** NOT ** sealed in order to allow projects for which the security limit described bellow is not
// really a concern (for instance if they are only storing an OAuth token) to inherit and provide they own
// implementation of 'IPersister'.
partial class PasswordVault
{
	[NotImplemented("IS_UNIT_TESTS", "__CODEBRIX_DESKTOP__", "__NETSTD_REFERENCE__", "__CODEBRIX_CORE__")]
	public PasswordVault()
	{
#if true
		throw new NotImplementedException();
#else
		throw new NotSupportedException(@"There is no way to properly persist secured content on WebAssembly.
At the opposite of other platforms, we cannot properly store a secret in a secured enclave which ensure that our secret
won't be accessed by any untrusted code (e.g. cross-site scripting).");
#endif
	}
}
#endif
