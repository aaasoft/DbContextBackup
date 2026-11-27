using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace DbContextBackup.Test.Model
{
    [DisplayName("Book Model")]
    public class Book
    {
        [Key]
        [MaxLength(100)]
        [Comment("书编号")]
        public string Id { get; set; }
        [Comment("书名称")]
        public string Name { get; set; }
        [Comment("ISBN")]
        public string ISBN { get; set; }
        [Comment("阅读数量")]
        public int ReadCount { get; set; }
        [Comment("是否阅读")]
        public bool? IsRead { get; set; }
    }
}
