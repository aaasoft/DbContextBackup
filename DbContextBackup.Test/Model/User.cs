using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DbContextBackup.Test.Model
{
    [DisplayName("User Model")]
    public class User
    {
        [Key]
        [MaxLength(100)]
        [Comment("用户编号")]
        public string Id { get; set; }
        [Comment("用户名称")]
        public string Name { get; set; }
    }
}
