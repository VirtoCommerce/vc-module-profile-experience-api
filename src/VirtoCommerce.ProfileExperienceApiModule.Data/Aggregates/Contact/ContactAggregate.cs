using System.Linq;
using VirtoCommerce.CustomerModule.Core.Model;

namespace VirtoCommerce.ProfileExperienceApiModule.Data.Aggregates.Contact
{
    public class ContactAggregate : MemberAggregateRootBase
    {
        public CustomerModule.Core.Model.Contact Contact => Member as CustomerModule.Core.Model.Contact;
        public string StoreId { get; set; }

        /// <summary>
        /// The contact's effective membership status in <see cref="MembershipOrganizationId"/>, when the list the contact
        /// came from resolved it (the members of an organization); null otherwise.
        /// </summary>
        public string MembershipStatus { get; set; }

        /// <summary>
        /// The organization <see cref="MembershipStatus"/> is for.
        /// </summary>
        public string MembershipOrganizationId { get; set; }

        /// <summary>
        /// The contact is listed by an organization it is not an active member of (invited, rejected or removed),
        /// so only its invitation data is shown.
        /// </summary>
        public virtual bool IsInvitationView => !string.IsNullOrEmpty(MembershipStatus) && !Services.OrganizationMembershipStatuses.IsActive(MembershipStatus);

        public override Member Member
        {
            get => base.Member;
            set
            {
                base.Member = value;

                if (Contact != null && string.IsNullOrEmpty(Contact.FullName))
                {
                    Contact.FullName = string.Join(" ", Contact.FirstName, Contact.LastName);
                }

                StoreId = Contact?.SecurityAccounts?.Select(x => x.StoreId).FirstOrDefault();
            }
        }

        public virtual ContactAggregate UpdatePersonalDetails(PersonalData personalDetails)
        {
            Contact.FirstName = personalDetails.FirstName;
            Contact.LastName = personalDetails.LastName;
            Contact.MiddleName = personalDetails.MiddleName;
            Contact.FullName = personalDetails.FullName;

            return this;
        }
    }
}
