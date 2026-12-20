using System;
using BatLedBlinky.Core;

namespace BatLedBlinky.Hook;

public static class Program
{
    public static int Main(string[] args) =>
        HookProgram.Run(args, AppContext.BaseDirectory, output: Console.Out);
}
