// OnClick of the scene's generic triggers: records that the click reached the trigger.
void main()
{
    WriteTimestampedLogEntry("VISUAL|note|clicked|" + GetTag(OBJECT_SELF) + "|" + GetName(GetClickingObject()));
}
