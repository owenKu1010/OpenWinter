void main()
{
    WriteTimestampedLogEntry("VISUAL|note|clicked|" + GetTag(OBJECT_SELF) + "|" + GetName(GetClickingObject()));
}
