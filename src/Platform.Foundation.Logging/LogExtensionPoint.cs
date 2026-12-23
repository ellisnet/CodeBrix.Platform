#nullable enable

using System;

namespace CodeBrix.Platform.Foundation.Logging //Was previously: Uno.Foundation.Logging
{
	internal static class LogExtensionPoint
	{
		private static LoggerFactory _loggerFactory = new LoggerFactory();

		private static class Container<T>
		{
			internal static readonly Logger Logger = _loggerFactory.CreateLogger(typeof(T));
		}

		public static LoggerFactory Factory => _loggerFactory;

		/// <summary>
		/// Gets a <see cref="Logger"/> for the specified type.
		/// </summary>
		/// <param name="forType"></param>
		/// <returns></returns>
		public static Logger Log(this Type forType)
			=> _loggerFactory.CreateLogger(forType);

		/// <summary>
		/// Gets a logger instance for the current types
		/// </summary>
		/// <typeparam name="T">The type for which to get the logger</typeparam>
		/// <param name="instance"></param>
		/// <returns>A logger for the type of the instance</returns>
		public static Logger Log<T>(this T instance)
			=> Container<T>.Logger;

		private static Logger? Log<T>(this T instance, LogLevel level)
		{
			var logger = Container<T>.Logger;
			return logger.IsEnabled(level) ? logger : null;
		}

		public static Logger? LogError<T>(this T instance) => instance.Log(LogLevel.Error);
		public static Logger? LogWarn<T>(this T instance) => instance.Log(LogLevel.Warning);
		public static Logger? LogInfo<T>(this T instance) => instance.Log(LogLevel.Information);
		public static Logger? LogDebug<T>(this T instance) => instance.Log(LogLevel.Debug);
		public static Logger? LogTrace<T>(this T instance) => instance.Log(LogLevel.Trace);

		// A static class logs with typeof(X). Without these, the generic methods above take the call with T = System.Type:
		// every such class then shares one logger, named "System.Type", which stays silent for good when the first of
		// them logged before the application set its logging up.
		public static Logger? LogError(this Type forType) => ForType(forType, LogLevel.Error);
		public static Logger? LogWarn(this Type forType) => ForType(forType, LogLevel.Warning);
		public static Logger? LogInfo(this Type forType) => ForType(forType, LogLevel.Information);
		public static Logger? LogDebug(this Type forType) => ForType(forType, LogLevel.Debug);
		public static Logger? LogTrace(this Type forType) => ForType(forType, LogLevel.Trace);

		private static Logger? ForType(Type forType, LogLevel level)
		{
			var logger = _loggerFactory.CreateLogger(forType);
			return logger.IsEnabled(level) ? logger : null;
		}
	}
}
