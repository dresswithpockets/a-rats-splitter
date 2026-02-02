using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace RatSplitter.Game;

/*
 * Equipment:
 *  starter_leaf
 *  starter_?     # nosering?
 *  starter_?     # headphones?
 *  gantTeresal   # teresal climbing gloves
 *  cap_PIECES
 *  shirt_PIECES
 *  belt_PIECES
 *  CH_cap_grade1 # cheese hunter cap
 *  mustache_A
 *  bandanaMut_A  # nose hankie
 *
 * Scents:
 *  Scent_Yum
 *  Scent_Danger
 *  Scent_Cheese
 *  Scent_Material # (Dirt)
 *
 * CollectiblesUnique:
 *  Oil
 *  CigYoshi
 *  CarnivalTicket
 */

public enum SplitType
{
    Equipment,
    Event,
    Scent,
    Collectible,
    UniqueCollectible,
    GlobalExit,
    LocalExit,
    Dialogue,
}

public record GlobalExit(string LevelName, int GlobalExitId)
{
    public string Serialize() => $"{LevelName}:{GlobalExitId}";

    public static GlobalExit Deserialize(string input)
    {
        var sides = input.Split(':');
        Debug.Assert(sides.Length == 2);

        var levelName = sides[0];
        var exitId = int.Parse(sides[1]);

        return new GlobalExit(levelName, exitId);
    }
}

public record LocalExit(string LevelName, int FromExitId, int ToExitId)
{
    public string Serialize() => $"{LevelName}:{FromExitId}:{ToExitId}";

    public static LocalExit Deserialize(string input)
    {
        var sides = input.Split(':');
        Debug.Assert(sides.Length == 3);

        var levelName = sides[0];
        var fromId = int.Parse(sides[1]);
        var toId = int.Parse(sides[2]);

        return new LocalExit(levelName, fromId, toId);
    }
}

public record Split(SplitType SplitType, string? Value, GlobalExit? GlobalExit, LocalExit? LocalExit)
{
    public string Serialize()
    {
        var rightSide = SplitType switch
        {
            SplitType.GlobalExit => GlobalExit!.Serialize(),
            SplitType.LocalExit => LocalExit!.Serialize(),
            _ => Value,
        };

        var leftSide = SplitTypeNameMap[SplitType];

        return $"({leftSide} {rightSide})";
    }

    public static Split Deserialize(string input)
    {
        Debug.Assert(input.StartsWith("("));
        Debug.Assert(input.EndsWith(")"));
        Debug.Assert(input.Length > 2);

        var sides = input.Substring(1, input.Length - 2).Split(' ');
        Debug.Assert(sides.Length == 2);

        var splitType = NameSplitTypeMap[sides[0]];
        return splitType switch
        {
            SplitType.GlobalExit => new Split(splitType, null, GlobalExit.Deserialize(sides[1]), null),
            SplitType.LocalExit => new Split(splitType, null, null, LocalExit.Deserialize(sides[1])),
            _ => new Split(splitType, sides[1], null, null)
        };
    }

    private static readonly Dictionary<SplitType, string> SplitTypeNameMap = new()
    {
        [SplitType.Equipment] = "E",
        [SplitType.Event] = "V",
        [SplitType.Scent] = "S",
        [SplitType.Collectible] = "C",
        [SplitType.UniqueCollectible] = "U",
        [SplitType.GlobalExit] = "G",
        [SplitType.LocalExit] = "L",
        [SplitType.Dialogue] = "D",
    };

    private static readonly Dictionary<string, SplitType> NameSplitTypeMap;

    static Split()
    {
        NameSplitTypeMap = SplitTypeNameMap.ToDictionary(k => k.Value, k => k.Key);
    }
}

public record SplitInfo(Split[] Splits)
{
    public static void AddConverters()
    {
        TomlTypeConverter.AddConverter(typeof(SplitInfo), new TypeConverter
        {
            ConvertToObject = FromTomlString,
            ConvertToString = ToTomlString,
        });
    }

    public static string ToTomlString(object input, Type type)
    {
        // formats:
        // (Equip equip_name)
        // (Collect collectible_type)
        // (CollectUnique collectible_name)
        // (Scent scent_name)
        // (GExit level_name:global_id)
        // (LExit level_name:from_id:to_id)
        // (Dialogue dialogue_name)
        //
        // item names can be patterns i.e StartProp_* for all three start props

        Debug.Assert(type == typeof(SplitInfo));
        Debug.Assert(input is SplitInfo);
        var splitInfo = (SplitInfo)input;

        var sb = new StringBuilder();
        foreach (var split in splitInfo.Splits)
        {
            sb.Append(split.Serialize());
            sb.Append(" ");
        }

        return sb.ToString();
    }

    public static object FromTomlString(string input, Type type)
    {
        Debug.Assert(type == typeof(SplitInfo));
        
        input = input.Trim();
        var inEntry = false;
        var splits = new List<Split>();
        var currentEntry = new StringBuilder();
        foreach (var c in input)
        {
            if (char.IsWhiteSpace(c) && !inEntry)
                continue;

            currentEntry.Append(c);
            if (c == '(')
            {
                inEntry = true;
                continue;
            }

            if (c == ')')
            {
                inEntry = false;
                var split = Split.Deserialize(currentEntry.ToString());
                splits.Add(split);
                currentEntry.Clear();
            }
        }
        
        Debug.Assert(currentEntry.ToString().Length == 0);
        return new SplitInfo(splits.ToArray());
    }
}