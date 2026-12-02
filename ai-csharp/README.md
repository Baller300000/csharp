# Mayper C# inference

Runs the existing character-level transformer checkpoint from C# on .NET 11.
The PyTorch checkpoint is included as `mayper.pt`; `mayper.json` contains the
weights used by the C# inference app.

To regenerate the JSON weights, install Python and PyTorch, then run:

```powershell
python export_checkpoint.py
```

Run inference from this directory with the .NET 11 SDK:

```powershell
dotnet run -- mayper.json
```

The app prints 200 sampled characters. To use a different exported model file,
pass its path as the first argument. Dataset and fine-tuning files are not
needed for inference.
