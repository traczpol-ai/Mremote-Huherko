using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using HuherkoRemote.App;

// ReSharper disable ArrangeAccessorOwnerBody

namespace HuherkoRemote.Tools.Cmdline
{
    [SupportedOSPlatform("windows")]
    //
    //* Arguments class: application arguments interpreter
    //*
    //* Authors:		R. LOPES
    //* Contributors:	R. LOPES
    //* Created:		25 October 2002
    //* Modified:		28 October 2002
    //*
    //* Version:		1.0
    //
    public class CmdArgumentsInterpreter
    {
        private readonly StringDictionary _parameters;

        // Retrieve a parameter value if it exists
        public string this[string param] => (_parameters[param]);

        public CmdArgumentsInterpreter(IEnumerable<string> args)
        {
            _parameters = [];
            Regex switchPattern = new("^(?:--?|/)(?<name>[^=:]*)(?:[=:](?<value>.*))?$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
            Regex remover = new("^[\'\"]?(.*?)[\'\"]?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
            string waitingParameter = null;

            // Valid parameters forms:
            // {-,/,--}param{ ,=,:}((",')value(",'))
            // Examples: -param1 value1 --param2 /param3:"Test-:-work" /param4=happy /param5: value5

            try
            {
                foreach (string txt in args)
                {
                    Match match = switchPattern.Match(txt);
                    if (!match.Success)
                    {
                        // A value for the parameter before it. It is taken whole: a path holds a colon itself.
                        if (waitingParameter != null)
                            AddParameter(waitingParameter, remover.Replace(txt, "$1"));
                        waitingParameter = null;
                        continue;
                    }

                    // The last parameter is still waiting. With no value, set it to true.
                    if (waitingParameter != null)
                        AddParameter(waitingParameter, "true");

                    string name = match.Groups["name"].Value;
                    string value = match.Groups["value"].Value;
                    if (value.Length == 0)
                    {
                        waitingParameter = name;
                    }
                    else
                    {
                        AddParameter(name, remover.Replace(value, "$1"));
                        waitingParameter = null;
                    }
                }

                // In case a parameter is still waiting
                if (waitingParameter != null)
                    AddParameter(waitingParameter, "true");
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Creating new Args failed", ex);
            }
        }

        // The first value of a parameter counts.
        private void AddParameter(string name, string value)
        {
            if (!_parameters.ContainsKey(name))
                _parameters.Add(name, value);
        }
    }
}