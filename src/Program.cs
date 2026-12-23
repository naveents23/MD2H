// The md2h command line: turns Markdown files into web pages. See CommandLine for what it can do.

using Md2h.Site;

namespace Md2h;

public class Program {
   static int Main (string[] args) => CommandLine.Run (args, Console.Out, Console.Error);
}
