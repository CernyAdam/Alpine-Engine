using Alpine.Headless;

return args switch
{
    ["--day", ..] => DayReplayCli.Run(args, Console.Out, Console.Error),
    ["--carriers", ..] => CarriersCli.Run(args, Console.Out, Console.Error),
    _ => ReplayCli.Run(args, Console.Out, Console.Error)
};
