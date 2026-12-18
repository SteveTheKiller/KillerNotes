// What KillerNotes asks of WPF beyond the family compat layer in Kit.
// Controls with a peer of their own (PressableBorder and the like) build it on Avalonia's.
global using AutomationPeer = Avalonia.Automation.Peers.AutomationPeer;
global using AutomationControlType = Avalonia.Automation.Peers.AutomationControlType;
global using FrameworkElementAutomationPeer = KillerFamily.Compat.ElementPeer;
