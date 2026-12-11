# Hotspot Sequence Puzzle Manager

## Objective

Click a  number of hotspots at a specific order

## Setup

1. Create a game object and put the manager to it as a component
2. Set the "Must Active Camera" (or change it to whatever camera your project uses)
3. Create hotspots (and optionally sprites)
4. Each hotspot's click action should run Object -> Call Event -> Manager Object -> RegisterHit with the index of the hotspot to be hit
5. Add the hotspots to the manager, optionally add click sound and sprite changers.
6. Either put the correct sequence in the manager, or define a global string variable like "0,3,2,1" and put it's ID to the manager in order to load the correct sequence from it.
7. Set a win sound and an Action List to be executed on success.
8. Optionally set error mode to Sliding Window or Strict process.
