import argparse
import json

import torch


def main():
    parser = argparse.ArgumentParser(
        description="Export the Mayper PyTorch checkpoint for the C# inference app."
    )
    parser.add_argument("checkpoint", nargs="?", default="mayper.pt")
    parser.add_argument("-o", "--output", default="mayper.json")
    args = parser.parse_args()

    checkpoint = torch.load(args.checkpoint, map_location="cpu", weights_only=True)
    exported = {
        "chars": checkpoint["chars"],
        "weights": {
            name: tensor.detach().cpu().contiguous().view(-1).tolist()
            for name, tensor in checkpoint["weights"].items()
        },
    }
    with open(args.output, "w", encoding="utf-8") as file:
        json.dump(exported, file, ensure_ascii=True, separators=(",", ":"))
    print(f"Exported checkpoint to {args.output}")


if __name__ == "__main__":
    main()
