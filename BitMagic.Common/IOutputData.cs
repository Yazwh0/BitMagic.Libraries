using System.Collections.Generic;

namespace BitMagic.Common
{
    public interface IOutputData : IDebuggerMapItem
    {
        byte[] Data { get; }
        uint[] DebugData { get; }
        bool RequiresReval { get; }
        List<string> RequiresRevalNames { get; }
        void ProcessParts(bool finalParse);
        void WriteToConsole(IEmulatorLogger logger);
    }

    public interface IDebuggerMapItem
    {
        int Address { get; set; } // settable for relocatable code
        bool CanStep { get; }
        public IScope Scope { get; }
        SourceFilePosition Source { get; }
    }

    public record SourceFilePosition
    {
        public string Name { get; set; } = "";
        public int LineNumber { get; set; }
        public string Source { get; set; } = "";
        public ISourceFile? SourceFile { get; set; }
        public SourceFilePosition()
        {
        }
        public override string ToString() => $"{Name}:{LineNumber}\n{Source}";

        /// <summary>
        /// Where this is for whoever wrote it: the line it came from rather than the one in the generated file.
        /// </summary>
        public string Where()
        {
            var file = SourceFile;
            var name = Name;
            var line = LineNumber;

            // the maps are 0 based
            while (file != null && line > 0 && line <= file.ParentMap.Count && file.ParentMap[line - 1].relativeId != -1)
            {
                var map = file.ParentMap[line - 1];
                file = file.Parents[map.relativeId];
                name = file.Name;
                line = map.relativeLineNumber + 1;
            }

            return $"line {line} in file '{name}'";
        }
    }
}
