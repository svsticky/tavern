using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Backend.Controllers.DTOs;
using Backend.Models.Domain;
using Backend.Models;
using Xunit;

namespace Backend.Tests.Controllers.DTOs
{
    public class DtoTests
    {
        [Fact]
        public void TestPostSpecificationQuestionDTO()
        {
            var dto = new PostSpecificationQuestionDTO
            {
                QuestionDutch = "Vraag",
                QuestionEnglish = "Question",
                Type = QuestionType.String,
                IsMandatory = true,
                IsPublic = true,
                Options = new List<string> { "Opt1" },
                ActivityId = 123
            };

            Assert.Equal("Vraag", dto.QuestionDutch);
            Assert.Equal("Question", dto.QuestionEnglish);
            Assert.Equal(QuestionType.String, dto.Type);
            Assert.True(dto.IsMandatory);
            Assert.True(dto.IsPublic);
            Assert.Contains("Opt1", dto.Options);
            Assert.Equal(123u, dto.ActivityId);
        }

        [Fact]
        public void TestPostEnrollmentResponseDTO()
        {
            var guid = Guid.NewGuid();
            var dto = new PostEnrollmentResponseDTO
            {
                ActivityId = 456,
                MemberId = guid
            };

            Assert.Equal(456u, dto.ActivityId);
            Assert.Equal(guid, dto.MemberId);
        }

        [Fact]
        public void TestMemberUpdateDTO()
        {
            var dob = DateTimeOffset.UtcNow.AddYears(-25);
            var dto = new MemberUpdateDTO
            {
                StudentNumber = "s9999999",
                FirstName = "Alice",
                LastName = "Smith",
                Email = "alice@example.com",
                PhoneNumber = "0611223344",
                Street = "Kerkstraat",
                HouseNumber = "45a",
                PostalCode = "7511AA",
                City = "Enschede",
                DateOfBirth = dob,
                ParentPhoneNumber = "0699887766",
                Notes = "Some note",
                PreferredLanguage = Language.EN,
                Gratie = true,
                LidVanVerdienste = true,
                EreLid = false,
                Begunstiger = true,
                Suspended = false
            };

            Assert.Equal("s9999999", dto.StudentNumber);
            Assert.Equal("Alice", dto.FirstName);
            Assert.Equal("Smith", dto.LastName);
            Assert.Equal("alice@example.com", dto.Email);
            Assert.Equal("0611223344", dto.PhoneNumber);
            Assert.Equal("Kerkstraat", dto.Street);
            Assert.Equal("45a", dto.HouseNumber);
            Assert.Equal("7511AA", dto.PostalCode);
            Assert.Equal("Enschede", dto.City);
            Assert.Equal(dob, dto.DateOfBirth);
            Assert.Equal("0699887766", dto.ParentPhoneNumber);
            Assert.Equal("Some note", dto.Notes);
            Assert.Equal(Language.EN, dto.PreferredLanguage);
            Assert.True(dto.Gratie);
            Assert.True(dto.LidVanVerdienste);
            Assert.False(dto.EreLid);
            Assert.True(dto.Begunstiger);
            Assert.False(dto.Suspended);
        }

        [Fact]
        public void TestGroupResponseDTO()
        {
            var dto = new GroupResponseDTO
            {
                Id = 777,
                Name = "Gala",
                Active = true,
                Type = GroupType.Committee,
                GroupPicturePath = "images/gala.png"
            };

            Assert.Equal(777u, dto.Id);
            Assert.Equal("Gala", dto.Name);
            Assert.True(dto.Active);
            Assert.Equal(GroupType.Committee, dto.Type);
            Assert.Equal("images/gala.png", dto.GroupPicturePath);
        }
    }

    public class LineEndingNormalizationDtoTests
    {
        [Fact]
        public void AnnouncementDTOs_Content_NormalizeCrlfToLf()
        {
            var post = new PostAnnouncementDTO { TitleDutch = "T", TitleEnglish = "T", ContentDutch = "a\r\nb", ContentEnglish = "c\rd" };
            var update = new UpdateAnnouncementDTO { TitleDutch = "T", TitleEnglish = "T", ContentDutch = "a\r\nb", ContentEnglish = "c\rd" };

            Assert.Equal("a\nb", post.ContentDutch);
            Assert.Equal("c\nd", post.ContentEnglish);
            Assert.Equal("a\nb", update.ContentDutch);
            Assert.Equal("c\nd", update.ContentEnglish);
        }

        [Fact]
        public void ExternalLinkDTOs_Descriptions_NormalizeCrlfToLf()
        {
            var post = new PostExternalLinkDTO { TitleDutch = "T", TitleEnglish = "T", DescriptionDutch = "a\r\nb", DescriptionEnglish = "c\rd", Url = "https://x" };
            var update = new ExternalLinkUpdateDTO { TitleDutch = "T", TitleEnglish = "T", DescriptionDutch = "a\r\nb", DescriptionEnglish = "c\rd", Url = "https://x", SortOrder = 0 };

            Assert.Equal("a\nb", post.DescriptionDutch);
            Assert.Equal("c\nd", post.DescriptionEnglish);
            Assert.Equal("a\nb", update.DescriptionDutch);
            Assert.Equal("c\nd", update.DescriptionEnglish);
        }

        [Fact]
        public void RegisterReasonDTOs_Descriptions_NormalizeCrlfToLf()
        {
            var post = new PostRegisterReasonDTO { TitleDutch = "T", TitleEnglish = "T", DescriptionDutch = "a\r\nb", DescriptionEnglish = "c\rd" };
            var update = new RegisterReasonUpdateDTO { TitleDutch = "T", TitleEnglish = "T", DescriptionDutch = "a\r\nb", DescriptionEnglish = "c\rd", SortOrder = 0 };

            Assert.Equal("a\nb", post.DescriptionDutch);
            Assert.Equal("c\nd", post.DescriptionEnglish);
            Assert.Equal("a\nb", update.DescriptionDutch);
            Assert.Equal("c\nd", update.DescriptionEnglish);
        }

        [Fact]
        public void AnnouncementDTO_ContentOf1000CharsWithCrlf_PassesValidation()
        {
            // 999 characters + one line break: 1000 in the editor, 1001 if sent as CRLF.
            var text = new string('a', 499) + "\r\n" + new string('b', 500);
            var dto = new PostAnnouncementDTO { TitleDutch = "T", TitleEnglish = "T", ContentDutch = text, ContentEnglish = text };

            var results = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
            var valid = System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
                dto, new System.ComponentModel.DataAnnotations.ValidationContext(dto), results, validateAllProperties: true);

            Assert.True(valid, string.Join(", ", results.Select(r => r.ErrorMessage)));
        }
    }
}
