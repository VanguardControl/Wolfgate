"""Turns Coyote Frontier's Nash.yml into Resources/Maps/_WG/SocialServer/nash.yml.

convert_nash.py <Nash.yml>

Entities, floors and components Wolfgate lacks are swapped for its own equivalent or left out. So is everything
players could sell goods to, the gun vendors, and the shipyard consoles whose whole list the social server doesn't sell.
"""
import re
import sys
from pathlib import Path

OUT = Path(__file__).resolve().parents[3] / "Resources/Maps/_WG/SocialServer/nash.yml"

SWAP = {
    "DVSmartFridge": "SmartFridge",
    "JukeboxPOI": "Jukebox",
    "PlushieVoid": "PlushieVox",
    "PosterLegitSafetyMothPills": "PosterLegitSafetyMothEpi",
    "UniformPrinterStaff": "UniformPrinter",
    "VendingMachineAutoTuneVendPOI": "VendingMachineAutoTuneVend",
}
DROP = {
    "BusScheduleRoute1", "BusScheduleRoute3", "ClothingNeckCollarEngi", "DefaultStationBeaconFrontierDockDrydock",
    "DefaultStationBeaconFrontierDockSeven", "FarmCubeBox", "MailSpamLetter", "ParcelDropoffPOI", "SnailCube",
    "SpawnPointCurator", "SpawnPointFoodService", "SpawnPointJournalist", "SpawnPointMassageTherapist",
    "SpawnPointMedicalNurse", "SpawnPointTherapist", "SpawnPointValet", "TennisBall", "VendingMachineKink", "VendingMachinePickNPackPOI",
}
# Ways to earn, and consoles that would only show an empty list.
TRADE = {
    "CargoPalletSell", "ComputerShipyardExpedition", "ComputerShipyardScrap", "ComputerShipyardSr",
    "ComputerTabletopMarketConsoleNFNormal", "ComputerTabletopPalletConsoleNFHighMarket", "CrateMachine",
    "GasSaleConsoleHigh", "GasSalePoint",
}
GUNS = {"LessLethalVendingMachinePOI", "VendingMachineAmmoPOI"}
TILES = {"FloorLightMosaicWood": "FloorWood"}
DROP_COMPONENTS = {"CryoBraindeads", "StationBusDepot"}


def convert(text):
    head, *blocks = re.split(r"(?m)^(?=- proto:)", text)
    for old, new in TILES.items():
        head = re.sub(rf"(?m)^(  \d+: ){old}$", rf"\g<1>{new}", head)
    kept, gone = [], set()
    for block in blocks:
        name = re.match(r"- proto: ?(\S*)", block)[1].strip('"')
        if name in DROP | TRADE | GUNS:
            gone.update(re.findall(r"(?m)^  - uid: (\d+)", block))
            continue
        if name in SWAP:
            block = block.replace(name, SWAP[name], 1)
        for component in DROP_COMPONENTS:
            block = re.sub(rf"(?m)^    - type: {component}\n(?:      .*\n)*", "", block)
        kept.append(block)
    body = "".join(kept)
    # Lists of links, such as a console's devices, may name something left out.
    for uid in gone:
        body = re.sub(rf"(?m)^ +- {uid}\n", "", body)
        for line in re.findall(rf"(?m)^.*\b{uid}\b.*$", body):
            if not re.search(rf"uid: {uid}$|\d+:|\.", line):
                print("still names", uid, ":", line.strip())
    return head + body


if __name__ == "__main__":
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(convert(Path(sys.argv[1]).read_text(encoding="utf-8")), encoding="utf-8", newline="\n")
