using System;
using UnityEngine;

// One page of the in-game assembly guide, written for one part of the robot. partId must match the
// partId of an AssemblyStepDef in the robot's steps asset, so the book always follows the real build.
[Serializable]
public class GuidePage
{
    [Tooltip("partId of the assembly step this page explains.")]
    public string partId;
    [TextArea(2, 5)] public string whatItIs;
    [TextArea(2, 6)] public string howToAttach;
    [TextArea(2, 5)] public string whyItMatters;
    [TextArea(1, 3)] public string tip;
    [Tooltip("Picture of the part. Rendered from the part prefab by Tools > Guide Book > Generate Part Images.")]
    public Texture2D image;
}

// The educational guide book for one robot kit, shown in the Guide Book modal ([G] in game).
// The book reads its step order and prerequisites from the robot's AssemblySteps, so only the
// explanations live here. A step without a page still gets an automatic page from the steps data.
[CreateAssetMenu(menuName = "SO101/Assembly Guide Book", fileName = "GuideBook")]
public class AssemblyGuideBook : ScriptableObject
{
    [Header("Cover & Overview")]
    public string bookTitle = "Assembly Guide";
    public string subtitle;
    [TextArea(3, 8)] public string introduction;
    public string[] learningGoals = new string[0];
    public string[] beforeYouStart = new string[0];
    [Tooltip("Picture of the finished robot, shown on the overview and final pages.")]
    public Texture2D coverImage;

    [Header("Step Pages")]
    public GuidePage[] pages = new GuidePage[0];

    [Header("Final Page")]
    public string finalTitle = "Test & Learn";
    [TextArea(3, 8)] public string finalText;
    public string[] finalChecklist = new string[0];

    public GuidePage FindPage(string partId)
    {
        if (pages == null || string.IsNullOrEmpty(partId)) return null;
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] != null && pages[i].partId == partId) return pages[i];
        }
        return null;
    }
}
