using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TUtils.Common.CommandLine.Common;

namespace TUtils.Common.CommandLine
{
	[System.Obsolete("CommandLineArgs is deprecated. Use System.CommandLine for new tools.", error: false)]
	public class CommandLineArgs : IEnumerable<ICommandLineArg>
	{
		#region private

		private string[] _commandLineArgs;
		private IEnumerable<CommandLineArgDefinitionBase> _commandArgDefs;

		#endregion

		#region public

		public IEnumerable<ICommandLineArg> Args { get; private set; }
		public IEnumerable<CommandLineArgDefinitionBase> CommandArgDefs => _commandArgDefs;

		public IEnumerable<string> ArgsRaw => _commandLineArgs;

		public ICommandLineArg this[string key]
		{
			get { return Args.FirstOrDefault(a => a.Key == key); }
		}

		public ICommandLineArg this[CommandLineArgDefinitionBase argDef] => this[argDef.Key];


		public static bool TryCreate(
			string[] commandLineArgsRaw,
			out CommandLineArgs commandLineArgs,
			out CommandLineParseResult result,
			params CommandLineArgDefinitionBase[] commandArgDefs)
		{
			commandLineArgs = new CommandLineArgs();
			result = commandLineArgs.Init(commandLineArgsRaw, commandArgDefs);
			return result.Succeeded;
		}

		public CommandLineParseResult Init(string[] commandLineArgs, params CommandLineArgDefinitionBase[] commandArgDefs)
		{
			_commandArgDefs = commandArgDefs;
			_commandLineArgs = commandLineArgs;

			var parsedArguments = ParseDefinedArguments(commandLineArgs, commandArgDefs);
			Args = parsedArguments;

			return new CommandLineParseResult().Init(
				succeeded: parsedArguments.Count == commandArgDefs.Length,
				failedCommandArgs: commandArgDefs
					.Where(definition => parsedArguments.All(argument => argument.Key != definition.Key))
					.Select(definition => definition.Key));
		}

		private static List<ICommandLineArg> ParseDefinedArguments(
			string[] rawArguments,
			CommandLineArgDefinitionBase[] definitions)
		{
			var parsedArguments = new List<ICommandLineArg>();
			foreach (CommandLineArgDefinitionBase definition in definitions)
			{
				foreach (string rawArgument in rawArguments)
				{
					if (definition.TryGetCommandLineArg(rawArgument, out ICommandLineArg argument))
					{
						parsedArguments.Add(argument);
						break;
					}
				}
			}

			return parsedArguments;
		}

		IEnumerator<ICommandLineArg> IEnumerable<ICommandLineArg>.GetEnumerator()
		{
			return Args.GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return Args.GetEnumerator();
		}

		#endregion

	}
}