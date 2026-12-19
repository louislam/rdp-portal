using System;
using Xunit;

namespace RdpPortal.Tests
{
    public class StringUtilTests
    {
        [Theory]
        [InlineData("p@ssw0rd")]
        [InlineData("密码Password123")]
        [InlineData("")]
        public void EncryptThenDecrypt_RoundTrips(string plain)
        {
            var encrypted = plain.Encrypt();

            Assert.Equal(plain, encrypted.Decrypt());
        }

        [Fact]
        public void Encrypt_ProducesBase64DifferentFromPlainText()
        {
            const string plain = "p@ssw0rd";

            var encrypted = plain.Encrypt();

            Assert.NotEqual(plain, encrypted);
            Assert.NotEmpty(Convert.FromBase64String(encrypted));
        }

        [Fact]
        public void EscapeCsv_DoublesQuotes()
        {
            Assert.Equal("a\"\"b", StringUtil.EscapeCsv("a\"b"));
        }

        [Fact]
        public void EscapeCsv_KeepsPlainFieldUnchanged()
        {
            Assert.Equal("plain", StringUtil.EscapeCsv("plain"));
        }

        [Fact]
        public void EscapeCsv_NullBecomesEmptyString()
        {
            Assert.Equal("", StringUtil.EscapeCsv(null));
        }
    }
}
