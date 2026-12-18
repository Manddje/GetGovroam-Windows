using System.Threading.Tasks;

namespace App.MsiCreator
{
    internal class Program
    {
        public static async Task<int> Main(string[] args)
        {
            var engine = new Engine();
            return await engine.Run(args);
        }
    }
}
