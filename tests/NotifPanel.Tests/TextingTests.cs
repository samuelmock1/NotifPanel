using System.Text;
using NotifPanel.Core;

namespace NotifPanel.Tests;

public class TextingTests
{
    private static Notice Text(string from, string text, string subtitle = "") => Make.Notice("Messages", from, text) with { SourceApp = NoticeParser.IPhone, Subtitle = subtitle };
    private static readonly List<PhoneEntry> None = [];

    [Fact]
    public void Reads_the_inbox()
    {
        const string xml = """
            <?xml version="1.0"?><MAP-msg-listing version="1.0">
            <msg handle="1" subject="5 &gt; 3 &amp; &quot;ok&quot;" datetime="20261226T120000" sender_name="Mum" sender_addressing="+61412345678" type="SMS_GSM" />
            <msg handle="2" subject="a > b" sender_name="Dad" sender_addressing="0487654321"/>
            </MAP-msg-listing>
            """;
        Assert.Equal([new("Mum", "+61412345678", "5 > 3 & \"ok\""), new("Dad", "0487654321", "a > b")], Texting.ReadInbox(xml));
        Assert.Empty(Texting.ReadInbox("nonsense"));
    }

    [Fact]
    public void Reads_contacts() => Assert.Equal(
        [new("Mum", "+61 412 345 678"), new("Mum", "0298765432"), new("Alex, the plumber", "0400000001")],
        Texting.ReadContacts("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Mum\r\nTEL;TYPE=CELL:+61 412 345 \r\n 678\r\nitem1.TEL:0298765432\r\nEND:VCARD\r\n" +
            "BEGIN:VCARD\r\nFN:Alex\\, the plumber\r\nTEL:0400000001\r\nEND:VCARD\r\nBEGIN:VCARD\r\nTEL:none\r\nEND:VCARD\r\n"));

    [Fact]
    public void Only_iphone_messages_count_and_groups_are_noticed()
    {
        Assert.True(Texting.IsText(Text("Mum", "hi")));
        Assert.False(Texting.IsText(Make.Notice("Messages")));
        Assert.False(Texting.IsText(Text("Mum", "hi") with { App = "WhatsApp" }));
        Assert.True(Texting.IsGroup(Text("Mum", "hi", "Family")));
        Assert.False(Texting.IsGroup(Text("Mum", "hi")));
    }

    [Fact]
    public void Two_people_with_one_name_are_told_apart_by_the_message()
    {
        List<PhoneEntry> inbox = [new("Samuel", "0411111111", "see you soon"), new("Samuel", "0422222222", "what time?")];
        Assert.Equal("0422222222", Texting.FindNumber(Text("Samuel", "what time?"), inbox, None).Number);
        var unsure = Texting.FindNumber(Text("Samuel", "something else"), inbox, None);
        Assert.Null(unsure.Number);
        Assert.Contains("more than one", unsure.Problem);
        inbox.Add(new("Samuel", "0411111111", "what time?"));
        Assert.Null(Texting.FindNumber(Text("Samuel", "what time?"), inbox, None).Number);
    }

    [Fact]
    public void Similar_names_and_short_similar_messages_are_not_mixed_up()
    {
        Assert.Null(Texting.FindNumber(Text("Alex", "hi"), [new("Alex Carter", "0411111111", "hi")], None).Number);
        List<PhoneEntry> inbox = [new("Sam", "0411111111", "ok"), new("Sam", "0422222222", "okay")];
        Assert.Equal("0411111111", Texting.FindNumber(Text("Sam", "ok"), inbox, None).Number);
    }

    [Fact]
    public void Contacts_fill_the_gap_when_there_is_only_one_number()
    {
        Assert.Equal("+61412345678", Texting.FindNumber(Text("Mum", "hi"), None, [new("mum", "+61 412 345 678"), new("Mum", "0412345678")]).Number);
        Assert.Null(Texting.FindNumber(Text("Mum", "hi"), None, [new("Mum", "0412345678"), new("Mum", "0298765432")]).Number);
        Assert.Null(Texting.FindNumber(Text("Mum", "hi"), None, None).Number);
    }

    [Fact]
    public void Unknown_numbers_work_but_company_names_and_emails_do_not()
    {
        Assert.Equal("+447700900123", Texting.FindNumber(Text("+44 7700 900123", "hi"), None, None).Number);
        Assert.Null(Texting.FindNumber(Text("MyBank", "code 1"), [new("MyBank", "MyBank", "code 1")], None).Number);
        Assert.Null(Texting.FindNumber(Text("Jo", "hi"), [new("Jo", "jo@example.com", "hi")], None).Number);
    }

    [Fact]
    public void Writes_the_message_with_the_right_length()
    {
        var written = Encoding.UTF8.GetString(Texting.Write("+61 412 345 678", "Hi 😀\nEND:MSG"));
        Assert.Contains("TEL:+61412345678\r\n", written);
        var start = written.IndexOf("BEGIN:MSG", StringComparison.Ordinal);
        var message = written[start..written.IndexOf("END:BBODY", StringComparison.Ordinal)];
        Assert.Equal("BEGIN:MSG\r\nHi 😀\r\n/END:MSG\r\nEND:MSG\r\n", message);
        Assert.Contains($"LENGTH:{Encoding.UTF8.GetByteCount(message)}\r\n", written);
    }
}
