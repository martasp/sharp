using System.Numerics;
using Raylib_cs;

Raylib.SetTraceLogLevel(TraceLogLevel.Warning);

var headless = args.Contains("--headless");
if (headless) Raylib.SetConfigFlags(ConfigFlags.HiddenWindow);

var cubeColor = new Color(64, 196, 255, 255);
var edgeColor = new Color(255, 214, 96, 255);

Raylib.InitWindow(960, 640, "Sharp watch + raylib");
Raylib.SetTargetFPS(60);

var hex = $"#{cubeColor.R:X2}{cubeColor.G:X2}{cubeColor.B:X2}";
var iteration = Environment.GetEnvironmentVariable("DOTNET_WATCH_ITERATION") ?? "0";
Console.WriteLine($"SHARP_RAYLIB_START iteration={iteration} color={hex}");
Console.Out.Flush();

var camera = new Camera3D
{
    Position = new Vector3(5.5f, 3.5f, 5.5f),
    Target = Vector3.Zero,
    Up = Vector3.UnitY,
    FovY = 45.0f,
};

var angle = 0.0f;
var started = Environment.TickCount64;
while (!Raylib.WindowShouldClose())
{
    if (headless && Environment.TickCount64 - started >= 1000) break;

    angle += Raylib.GetFrameTime() * 1.1f;
    var radius = 6.0f;
    camera.Position = new Vector3(MathF.Cos(angle) * radius, 3.4f, MathF.Sin(angle) * radius);

    Raylib.BeginDrawing();
    Raylib.ClearBackground(new Color(12, 14, 20, 255));
    Raylib.BeginMode3D(camera);
    Raylib.DrawGrid(12, 1.0f);
    Rlgl.PushMatrix();
    Rlgl.Rotatef(angle * 65.0f, 0.55f, 1.0f, 0.2f);
    Raylib.DrawCube(Vector3.Zero, 2.2f, 2.2f, 2.2f, cubeColor);
    Raylib.DrawCubeWires(Vector3.Zero, 2.24f, 2.24f, 2.24f, edgeColor);
    Rlgl.PopMatrix();
    Raylib.EndMode3D();
    Raylib.DrawText("Sharp watch + raylib", 24, 24, 28, Color.White);
    Raylib.DrawText($"cube color {hex}", 24, 62, 20, cubeColor);
    Raylib.DrawText("Edit cubeColor in Program.cs, save, and watch restarts.", 24, 90, 18, new Color(160, 168, 180, 255));
    Raylib.DrawText($"iteration {iteration}", 24, 116, 18, new Color(160, 168, 180, 255));
    Raylib.EndDrawing();
}

Raylib.CloseWindow();
