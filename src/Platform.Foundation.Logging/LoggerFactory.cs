#nullable enable

using System;
using System.Collections.Generic;

namespace CodeBrix.Platform.Foundation.Logging //Was previously: Uno.Foundation.Logging
{
	internal class LoggerFactory
	{
		private static object _gate = new();
		private Dictionary<string, Logger> _loggers = new Dictionary<string, Logger>();
		private static Logger _nullLogger = new Logger(null);

		public static IExternalLoggerFactory? ExternalLoggerFactory { get; set; }

		public LoggerFactory()
		{
		}

		internal Logger CreateLogger(Type type)
			=> CreateLogger(type.FullName ?? type.Name);

		internal Logger CreateLogger(string name)
		{
			// Read once: another thread (the finalizer's, for one) may log while the factory is being replaced or cleared.
			var externalLoggerFactory = ExternalLoggerFactory;
			if (externalLoggerFactory == null)
			{
				return _nullLogger;
			}

			lock (_gate)
			{
				if (!_loggers.TryGetValue(name, out var logger))
				{
					_loggers[name] = logger = new Logger(externalLoggerFactory.CreateLogger(name));
				}

				return logger;
			}
		}
	}
}
