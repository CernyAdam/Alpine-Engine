using Alpine.Headless;

return args is ["--day", ..]
    ? DayReplayCli.Run(args, Console.Out, Console.Error)
    : ReplayCli.Run(args, Console.Out, Console.Error);
