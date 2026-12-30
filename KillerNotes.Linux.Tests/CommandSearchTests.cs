using KillerNotes.Services;
using Xunit;

namespace KillerNotes.Linux.Tests
{
    /// <summary>Thai texts carry a mark without a width between their words, which nobody types.</summary>
    public class CommandSearchTests
    {
        [Fact]
        public void TypedThaiFindsACommandWhoseNameHasWordMarks()
        {
            Assert.True(CommandSearch.Matches("แสดง\u200Bหรือ\u200Bซ่อน\u200Bสารบัญ", "Alt+O", "หรือซ่อน"));
            Assert.True(CommandSearch.Matches("แสดงหรือซ่อนสารบัญ", "Alt+O", "หรือ\u200Bซ่อน"));
            Assert.False(CommandSearch.Matches("แสดง\u200Bหรือ\u200Bซ่อน", "Alt+O", "ถังขยะ"));
        }

        [Fact]
        public void TheReportOfAnExportHasNoWordMarks()
        {
            var words = VaultExportText.From(_ => "ตาราง\u200Bที่\u200Bซ้อนกัน");
            Assert.Equal("ตารางที่ซ้อนกัน", words["Str_MdLoss_Tables"]);
        }
    }
}
