using App.MsiCreator.Commands;

using System.CommandLine;
using System.Threading.Tasks;

namespace App.MsiCreator
{
    public class Engine
    {
        private readonly RootCommand rootCommand;

        public Engine()
        {
            this.rootCommand = new RootCommand("Create Msi (.msi) package");
            this.rootCommand.Subcommands.Add(new CreateMsi().GetCommand());
        }

        public async Task<int> Run(string[] args)
        {
            if (args.Length > 0 && args[0].StartsWith("/MSBUILD:", System.StringComparison.OrdinalIgnoreCase))
            {
                // WixSharp runs this program after every build of the project, to create an installer.
                // There is nothing to package at that moment: an installer is created with the create command.
                return 0;
            }

            return await this.rootCommand.Parse(args).InvokeAsync();
        }
    }
}
