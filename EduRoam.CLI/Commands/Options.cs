using System.CommandLine;
using System.CommandLine.Parsing;
using System.IO;
using System.Linq;

using SharedResources = EduRoam.Localization.Resources;

namespace EduRoam.CLI.Commands
{
    public static class Options
    {
        public static Option<string> GetInstituteOption(bool optional = false)
        {
            var option = new Option<string>("--institute", "-i") { Description = SharedResources.OptionDescriptionInstitute };
            return optional ? option : Required(option);
        }

        public static Option<string> GetProfileOption(bool optional = false)
        {
            var option = new Option<string>("--profile", "-p") { Description = SharedResources.OptionDescriptionProfile };
            return optional ? option : Required(option);
        }

        public static Option<FileInfo> GetEapConfigOption() => new("--config", "-c")
        {
            Description = SharedResources.OptionDescriptionEAPConfig
        };

        public static Option<bool> GetForceOption() => new("--force", "-f")
        {
            Description = SharedResources.OptionDescriptionForce,
            DefaultValueFactory = _ => false
        };

        public static Option<string> GetQueryOption() => new("--query", "-q")
        {
            Description = SharedResources.OptionDescriptionQuery
        };

        public static Option<FileInfo> GetCertificatePathOption() => new("--certificate-path", "-cp")
        {
            Description = SharedResources.OptionDescriptionCertificatePath
        };

        /// <summary>
        /// Ensure the user has provided an Eap Config option or
        ///  both Institute and Profile options
        /// </summary>
        /// <param name="instituteOption"></param>
        /// <param name="profileOption"></param>
        /// <param name="eapConfigFileOption"></param>
        /// <param name="command"></param>
        public static void EnsureProperEapConfigSourceOptionsAreProvided(this Command command, Option<FileInfo> eapConfigFileOption, Option<string> instituteOption, Option<string> profileOption)
        {
            command.Validators.Add(result =>
            {
                var instituteOptionValue = result.GetValue(instituteOption);
                var profileOptionValue = result.GetValue(profileOption);
                var eapConfigFileArgValue = result.GetValue(eapConfigFileOption);

                if (eapConfigFileArgValue == null && (string.IsNullOrWhiteSpace(instituteOptionValue) || string.IsNullOrWhiteSpace(profileOptionValue)))
                {
                    result.AddError(string.Format(SharedResources.ErrorShowCommandOptions, Names(eapConfigFileOption), Names(instituteOption), Names(profileOption)));
                }
            });
        }

        private static string Names(Option option) => string.Join("\\", new[] { option.Name }.Concat(option.Aliases));

        /// <summary>
        /// The option must be given, with a value that is not empty
        /// </summary>
        private static Option<string> Required(Option<string> option)
        {
            option.Required = true;
            option.Validators.Add(result =>
            {
                if (!result.Tokens.Any())
                {
                    result.AddError(string.Format(SharedResources.OptionRequired, option.Name));
                }
                else if (string.IsNullOrWhiteSpace(result.Tokens[0].Value))
                {
                    result.AddError(string.Format(SharedResources.ErrorOptionIsEmpty, option.Name));
                }
            });

            return option;
        }
    }
}
